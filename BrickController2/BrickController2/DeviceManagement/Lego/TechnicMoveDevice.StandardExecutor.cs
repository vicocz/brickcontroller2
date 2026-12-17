using BrickController2.CreationManagement;
using System;
using System.Threading;
using System.Threading.Tasks;

using static BrickController2.Diagnostics.Logs;
using static BrickController2.Protocols.LegoWirelessProtocol;

namespace BrickController2.DeviceManagement.Lego;

internal partial class TechnicMoveDevice
{
    /// <summary>
    /// Standard mode: servo / stepper handling and direct motor output (PLAYVM is not used).
    /// </summary>
    private sealed class StandardExecutor(TechnicMoveDevice device) : IModeExecutor
    {
        private readonly StepperOutputs _stepperOutputs = new(3); // stepper channels A, B, C
        private readonly int[] _calibratedZeroAngles = new int[3]; // zero ABS angles for steering ABC channels

        public void Observe(ReadOnlySpan<byte> data)
        {
        }

        public ValueTask CleanupAsync(CancellationToken token) => ValueTask.CompletedTask;

        public void ResetValues()
        {
            // all channels to be initialized
            device._outputValues.Initialize();
        }

        public void SetOutput(int channel, Half value)
        {
            // virtual PLAYVM channel is ignored
            if (channel == CHANNEL_VM)
            {
                return;
            }

            if (device.GetOutputType(channel) == ChannelOutputType.StepperMotor)
            {
                // stepper channels are tracked independently of the output batch
                _stepperOutputs.SetInput(channel, value);
            }
            else
            {
                // A, B or C - use value as is
                device._outputValues.SetOutput(channel, value);
            }
        }

        public async Task<bool> SetupAsync(CancellationToken token)
        {
            for (int channel = CHANNEL_A; channel <= CHANNEL_C; channel++)
            {
                var channelConfig = device.ChannelConfigs.Get(channel);
                if (channelConfig.OutputType == ChannelOutputType.ServoMotor)
                {
                    await SetupChannelForPortInformationAsync(channel, token);
                    await ResetServoAsync(channel, channelConfig.ServoBaseAngle, token);
                }
                else if (channelConfig.OutputType == ChannelOutputType.StepperMotor)
                {
                    // configure angle reporting as for servo
                    if (!await SetupChannelForPortInformationAsync(channel, token) ||
                        !device.ChannelRelativePositions.Get(channel).IsUpdated)
                    {
                        return false;
                    }

                    // stepper origin is the current position, so zero steps hold the motor in place
                    _calibratedZeroAngles[channel] = device.ChannelRelativePositions.Get(channel).Current;
                    _stepperOutputs.Reset(channel);
                }
            }

            return true;
        }

        public async Task ResetAsync(int channel, float value, CancellationToken token)
        {
            var baseAngle = Convert.ToInt32(value * 180);
            await SetupChannelForPortInformationAsync(channel, token);
            await ResetServoAsync(channel, baseAngle, token);

            if (device.GetOutputType(channel) == ChannelOutputType.StepperMotor)
            {
                // reset position becomes the new stepper origin
                _calibratedZeroAngles[channel] += baseAngle;
                _stepperOutputs.Reset(channel);
            }
        }

        public ValueTask<bool> SendMotorAsync(int channel, Half value, CancellationToken token)
        {
            var channelConfig = device.ChannelConfigs.Get(channel);

            switch (channelConfig.OutputType)
            {
                case ChannelOutputType.StepperMotor:
                    // stepper channels are handled separately
                    return ValueTask.FromResult(true);

                case ChannelOutputType.ServoMotor:
                    // need to apply calibrated base angle as offset to reach correct position
                    var servoAngle = (int)value * device.GetMaxServoAngle(channel) / 100;
                    var absPosition = _calibratedZeroAngles[channel] + channelConfig.ServoBaseAngle + servoAngle;
                    var cmd = BuildPortOutput_GotoAbsPosition(device.GetPortId(channel), absPosition, servoSpeed: 50);
                    return device.WriteAsync(cmd, token);

                default:
                    return device.SendPortOutput_ValueAsync(channel, ToByte(value), token);
            }
        }

        public async ValueTask<ModeOutputs> SendAsync(CancellationToken token)
        {
            bool success = true;
            bool sent = false;

            for (int channel = CHANNEL_A; channel <= CHANNEL_C; channel++)
            {
                if (device.GetOutputType(channel) != ChannelOutputType.StepperMotor)
                {
                    continue;
                }

                if (!_stepperOutputs.TryGetPendingSteps(channel, out var steps))
                {
                    continue;
                }

                // absolute target keeps retries idempotent
                if (await SendPortOutput_StepperAsync(channel, steps, token))
                {
                    _stepperOutputs.Commit(channel, steps);
                    sent = true;
                }
                else
                {
                    success = false;
                }
            }

            return new ModeOutputs(success, sent);
        }

        private async ValueTask<bool> SendPortOutput_StepperAsync(int channel, int steps, CancellationToken token)
        {
            var targetPosition = _calibratedZeroAngles[channel]
                + steps * device.ChannelConfigs.Get(channel).StepperAngle;

            var portId = device.GetPortId(channel);
            var servoSpeed = channel == CHANNEL_C ? (byte)50 : (byte)30;
            var cmd = BuildPortOutput_GotoAbsPosition(portId, targetPosition, servoSpeed);

            return await device.WriteAsync(cmd, token);
        }

        private async ValueTask<bool> SetupChannelForPortInformationAsync(int channel, CancellationToken token)
        {
            try
            {
                var portId = device.GetPortId(channel);

                // setup channel to for Mode 3: GOPOS (Absolute Position), but no notifications
                var inputFormatForAbsAngleDisabled = BuildPortInputFormatSetup(portId, PORT_MODE_3, notification: PORT_VALUE_NOTIFICATION_DISABLED);
                await device.WriteAsync(inputFormatForAbsAngleDisabled, token);
                await Task.Delay(50, token);

                // query current GOPOS
                device.ChannelAbsPositions.ConsumeUpdate(channel); // clear existing value
                await device.WriteAsync([0x05, 0x00, MESSAGE_TYPE_PORT_INFORMATION_REQUEST, portId, 0x00], token);
                await AwaitPositionChangeAsync(() => device.ChannelAbsPositions.Get(channel),
                    TimeSpan.FromMilliseconds(250), token);

                // setup channel to report POS position regularly
                device.ChannelRelativePositions.ConsumeUpdate(channel); // clear existing value
                var inputFormatForRelAngle = BuildPortInputFormatSetup(portId, PORT_MODE_2);
                await device.WriteAsync(inputFormatForRelAngle, token);
                await Task.Delay(50, token);

                // explicitly request current POS value to guarantee an initial notification
                await device.WriteAsync([0x05, 0x00, MESSAGE_TYPE_PORT_INFORMATION_REQUEST, portId, 0x00], token);
                await AwaitPositionChangeAsync(() => device.ChannelRelativePositions.Get(channel),
                    TimeSpan.FromMilliseconds(250), token);

                // need to recalculate zero angle to support ABS POS commands
                _calibratedZeroAngles[channel] = CalculateCalibratedTarget(channel);

                return true;

                int CalculateCalibratedTarget(int channel, int targetBaseAngle = 0)
                {
                    int currentGopos = device.GetAbsPosition(channel);           // True physical angle (e.g., 90)
                    var position = device.ChannelRelativePositions.Get(channel); // Accumulated hub angle (e.g., 1080)

                    // Calculate the shortest physical distance to your target
                    // We use GOPOS here because it represents the actual hardware marker
                    int diffToTarget = NormalizeAngle(targetBaseAngle - currentGopos);

                    // Apply that physical difference to the Hub's accumulated POS
                    // If POS is 1080 and we need to move -90 degrees, the target is 990.
                    int targetHubPos = position.Current + diffToTarget;

                    return targetHubPos;
                }
            }
            catch
            {
                return false;
            }
        }

        private async ValueTask<bool> ResetServoAsync(int channel, int baseAngle, CancellationToken token)
        {
            try
            {
                // use simple Goto ABS position
                var portId = device.GetPortId(channel);
                var angle = _calibratedZeroAngles[channel] + baseAngle;
                var servoCmd = BuildPortOutput_GotoAbsPosition(portId, angle, servoSpeed: 0x28);
                await device.WriteAsync(servoCmd, token);

                // Wait for position to stabilize before allowing the output loop to start
                await AwaitStablePositionAsync(() => device.ChannelRelativePositions.Get(channel), TimeSpan.FromSeconds(2), token);
                Dump("Reset Servo", device.ChannelRelativePositions.Get(channel));

                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}

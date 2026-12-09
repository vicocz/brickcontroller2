using BrickController2.CreationManagement;
using BrickController2.DeviceManagement.IO;
using BrickController2.DeviceManagement.Lego;
using BrickController2.DeviceManagement.Macros;
using BrickController2.PlatformServices.BluetoothLE;
using BrickController2.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using static BrickController2.Diagnostics.Logs;
using static BrickController2.Protocols.LegoWirelessProtocol;

namespace BrickController2.DeviceManagement
{
    internal class TechnicMoveDevice : WirelessProtocolBasedDevice
    {
        public const int CHANNEL_VM = 12; // artificial channel to mimic combined AB ports in PLAYVM

        private const int CHANNEL_A = 0;
        private const int CHANNEL_B = 1;
        private const int CHANNEL_C = 2;
        private const int CHANNEL_1 = 3; // Light #1
        private const int CHANNEL_6 = 8; // Light #6
        private const int PLAYVM_CHANNEL_DRIVE = 0;
        private const int PLAYVM_CHANNEL_STEER = 1;
        private const string EnablePlayVmSettingName = "PlayVmEnabled";
        private const string BrakeMacroId = "Brake";
        private const string BrakeMacroNameKey = "TechnicMoveBrakeMacro";

        private static readonly IReadOnlyList<MacroDescriptor> PlayVmMacros =
        [
            new MacroDescriptor(id: BrakeMacroId,
                nameKey: BrakeMacroNameKey,
                scope: MacroScope.Channel,
                kind: MacroKind.OneShot,
                channels: [CHANNEL_VM]),
        ];

        private readonly OutputValuesGroup<Half> _outputValues = new(9);
        private readonly OutputValuesGroup<Half> _playVmValues = new(2);
        private readonly StepperOutputs _stepperOutputs = new(3); // stepper channels A, B, C

        private bool _applyPlayVmMode;
        private readonly int[] _calibratedZeroAngles = new int[3]; // zero ABS angles for steering ABC channels in non PLAYVM mode
        private readonly Lock _playVmLock = new();
        private bool _playVmBraking;       // latched brake state (held until non-zero drive input), guarded by _playVmLock
        private bool _playVmBrakePending;  // brake frame not yet delivered, guarded by _playVmLock
        private TaskCompletionSource<bool>? _playVmCalibrationTcs;

        public TechnicMoveDevice(string name,
            string address,
            IEnumerable<NamedSetting> settings,
            IDeviceRepository deviceRepository,
            IBluetoothLEService bleService)
            : base(name, address, deviceRepository, bleService)
        {
            // apply value (if any) or TRUE by default
            SetSettingValue(EnablePlayVmSettingName, settings, true);
        }

        public override DeviceType DeviceType => DeviceType.TechnicMove;
        public override int NumberOfChannels => 9;

        public bool EnablePlayVmMode => GetSettingValue(EnablePlayVmSettingName, true);

        public override bool SupportsMacros => EnablePlayVmMode;
        public override IReadOnlyList<MacroDescriptor> AvailableMacros => EnablePlayVmMode ? PlayVmMacros : [];

        public override async Task<bool> ExecuteMacroAsync(MacroInvocation invocation, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();

            if (invocation.DescriptorId == BrakeMacroId && invocation.Channel is int channel)
            {
                return channel switch
                {
                    CHANNEL_VM when _applyPlayVmMode => SetPlayVmBreak(),
                    _ => false,
                };
            }

            return false;

            bool SetPlayVmBreak()
            {
                lock (_playVmLock)
                {
                    // pending zero (never sent while braking) ensures resumed input is detected as a change
                    _playVmValues.SetOutput(PLAYVM_CHANNEL_DRIVE, Half.Zero);
                    _playVmBraking = true;
                    _playVmBrakePending = true;
                }
                return true;
            }
        }

        public override bool CanAutoCalibrateOutput(int channel) => false;
        public override bool CanResetOutput(int channel) => channel == CHANNEL_C; // only C channel supports reset

        public override bool CanChangeMaxServoAngle(int channel)
            => !EnablePlayVmMode && channel == CHANNEL_C;  // standard mode - C channel only

        public override bool IsOutputTypeSupported(int channel, ChannelOutputType outputType)
            => outputType switch
            {
                // motor if not PLAYVM for all channels, if PLAYVM only for other channels than C channel
                ChannelOutputType.NormalMotor => !EnablePlayVmMode || channel != CHANNEL_C,
                // servo for C channel only
                ChannelOutputType.ServoMotor => channel == CHANNEL_C,
                // stepper for standard mode but A,B,C channels only
                ChannelOutputType.StepperMotor => !EnablePlayVmMode && channel <= CHANNEL_C,

                // other types are not supported at all
                _ => false,
            };

        public override Task<DeviceConnectionResult> ConnectAsync(bool reconnect, Action<Device> onDeviceDisconnected, IEnumerable<ChannelConfiguration> channelConfigurations, bool startOutputProcessing, bool requestDeviceInformation, CancellationToken token)
        {
            // autodetect PLAYVM mode for A / B channels (as testing page should not be affected)
            _applyPlayVmMode = startOutputProcessing && EnablePlayVmMode &&
                channelConfigurations.Any(c => c.Channel == CHANNEL_VM || (c.Channel == CHANNEL_C && c.ChannelOutputType == ChannelOutputType.ServoMotor));

            return base.ConnectAsync(reconnect, onDeviceDisconnected, channelConfigurations, startOutputProcessing, requestDeviceInformation, token);
        }

        public override void SetOutput(int channel, float value)
        {
            var validatedValue = CutOutputValue(value);
            var rawValue = (Half)(100 * validatedValue);

            _ = channel switch
            {
                // store A+B virtual channel value for PLAYVM
                CHANNEL_VM => SetPlayVmDriveOutput(rawValue),
                // store C channel value for PLAYVM
                CHANNEL_C when _applyPlayVmMode => _playVmValues.SetOutput(PLAYVM_CHANNEL_STEER, rawValue),
                // stepper channels are tracked independently of the output batch
                >= CHANNEL_A and <= CHANNEL_C when GetOutputType(channel) == ChannelOutputType.StepperMotor => SetStepperOutput(channel, rawValue),
                // Light channels 1 - 6 require absolute value
                >= CHANNEL_1 and <= CHANNEL_6 => _outputValues.SetOutput(channel, Half.Abs(rawValue)),
                // rest of ports: such as A, B or C when not in PLAYVM mode (incl. stepper) - use value as is
                _ => _outputValues.SetOutput(CheckChannel(channel), rawValue)
            };

            bool SetPlayVmDriveOutput(Half value)
            {
                lock (_playVmLock)
                {
                    // only non-zero drive input releases the brake; zero input must not cancel it
                    if (value != Half.Zero)
                    {
                        _playVmBraking = false;
                        _playVmBrakePending = false;
                    }
                    return _playVmValues.SetOutput(PLAYVM_CHANNEL_DRIVE, value);
                }
            }
        }

        private bool SetStepperOutput(int channel, Half value)
        {
            _stepperOutputs.SetInput(channel, value);
            return true;
        }

        public override async Task ResetOutputAsync(int channel, float value, CancellationToken token)
        {
            CheckChannel(channel);

            var baseAngle = Convert.ToInt32(value * 180);
            await SetupChannelForPortInformationAsync(channel, token);
            await ResetServoAsync(channel, baseAngle, token);

            if (!_applyPlayVmMode && GetOutputType(channel) == ChannelOutputType.StepperMotor)
            {
                // reset position becomes the new stepper origin
                _calibratedZeroAngles[channel] += baseAngle;
                _stepperOutputs.Reset(channel);
            }
        }

        protected override byte GetPortId(int channelIndex) => channelIndex switch
        {
            0 => PORT_DRIVE_MOTOR_1,
            1 => PORT_DRIVE_MOTOR_2,
            2 => PORT_STEERING_MOTOR,
            3 or 4 or 5 or 6 or 7 or 8 => PORT_6LEDS,
            _ => throw new ArgumentException($"Value of channel '{channelIndex}' is out of supported range.", nameof(channelIndex))
        };

        protected override bool TryGetChannelIndex(byte portId, out int channelIndex)
        {
            channelIndex = portId switch
            {
                PORT_DRIVE_MOTOR_1 => 0,
                PORT_DRIVE_MOTOR_2 => 1,
                PORT_STEERING_MOTOR => 2,
                // all other ports (PORT_6LEDS, PORT_PLAYVM, PORT_HUB_LED, etc.) are not tracked
                _ => -1
            };
            return channelIndex >= 0;
        }

        protected override async ValueTask BeforeDisconnectAsync(CancellationToken token)
        {
            await base.BeforeDisconnectAsync(token);

            if (_applyPlayVmMode)
            {
                // reset hub LED
                var ledCmd = BuildPortOutput_DirectMode(PORT_HUB_LED, HUB_LED_MODE_COLOR, HUB_LED_COLOR_WHITE);
                await WriteNoResponseAsync(ledCmd, token: token);
                await DelayAsync(token);
            }
        }

        protected override async Task<bool> AfterConnectSetupAsync(bool requestDeviceInformation, CancellationToken token)
        {
            try
            {
                // wait until ports finish communicating with the hub
                await AwaitPeripheralsAttachedAsync(TimeSpan.FromSeconds(1), token);

                if (requestDeviceInformation)
                {
                    await RequestHubPropertiesAsync(token);
                }

                // hub LED
                var color = _applyPlayVmMode ? HUB_LED_COLOR_MAGENTA : HUB_LED_COLOR_WHITE;
                var ledCmd = BuildPortOutput_DirectMode(PORT_HUB_LED, HUB_LED_MODE_COLOR, color);
                await WriteAsync(ledCmd, token: token);
                await DelayAsync(token);

                // switch lights off
                var lightOffCmd = BuildPortOutput_PlayVm(vmCmd: PLAYVM_LIGHTS_OFF_OFF);
                await WriteAsync(lightOffCmd, token: token);
                var result = await SendPortOutput_6LedMaskAsync(PORT_6LEDS_ALL_LIGHTS, 0x00, token);
                await DelayAsync(token);

                // port configuration
                for (int channel = 0; channel < NumberOfChannels; channel++)
                {
                    var channelConfig = ChannelConfigs.Get(channel);
                    if (channelConfig.OutputType == ChannelOutputType.ServoMotor)
                    {
                        await SetupChannelForPortInformationAsync(channel, token);
                        await ResetServoAsync(channel, channelConfig.ServoBaseAngle, token);
                    }
                    else if (channelConfig.OutputType == ChannelOutputType.StepperMotor)
                    {
                        // configure angle reporting as for servo
                        if (!await SetupChannelForPortInformationAsync(channel, token) ||
                            !ChannelRelativePositions.Get(channel).IsUpdated)
                        {
                            return false;
                        }
                        // stepper origin is the current position, so zero steps hold the motor in place
                        _calibratedZeroAngles[channel] = ChannelRelativePositions.Get(channel).Current;
                        _stepperOutputs.Reset(channel);
                    }
                }

                return result;
            }
            catch
            {
                return false;
            }
        }

        protected override void ResetOutputValues()
        {
            base.ResetOutputValues();
            lock (_playVmLock)
            {
                _playVmBraking = false;
                _playVmBrakePending = false;
            }
            if (_applyPlayVmMode)
            {
                _playVmValues.Initialize();
                // output values - clear always lights — suppress initial burst to avoid flooding the hub
                _outputValues.Clear();
            }
            else
            {
                _playVmValues.Clear();
                // otherwise all channels to be initialized
                _outputValues.Initialize();
            }
        }

        protected override void InitializeChannelInfo()
        {
            base.InitializeChannelInfo();
            _calibratedZeroAngles.AsSpan().Clear();
            _stepperOutputs.ResetAll();
        }

        protected override async Task<bool> SendOutputValuesAsync(CancellationToken token)
        {
            try
            {
                // PLAYVM and stepper are mutually exclusive as stepper requires PLAYVM mode to be disabled
                bool stepperOk = true;
                bool stepperSent = false;
                if (_applyPlayVmMode)
                {
                    if (!await SendPlayVmOutputValueAsync(token))
                    {
                        return false;
                    }
                }
                else
                {
                    (stepperOk, stepperSent) = await SendStepperOutputsAsync(token);
                }

                // process changes for other channels as it's a light or a classic drive
                if (!_outputValues.TryGetChanges(out var changes))
                {
                    return stepperOk && stepperSent;
                }

                foreach (KeyValuePair<int, Half> change in changes)
                {
                    var value = ToByte(change.Value);
                    var channelOutputType = GetOutputType(change.Key);

                    var result = change.Key switch
                    {
                        // Light channels 1 - 6 require absolute value
                        >= CHANNEL_1 and <= CHANNEL_6 => await SendPortOutput_6LedAsync(ledIndex: change.Key - CHANNEL_1, value, token),
                        // all channels command - use original value
                        int.MaxValue => await SendAllOutputValuesAsync(change.Value, token),
                        CHANNEL_C when channelOutputType == ChannelOutputType.ServoMotor => await SendPortOutput_ServoAsync(change.Key, change.Value, token),
                        // stepper channels are handled separately
                        <= CHANNEL_C when channelOutputType == ChannelOutputType.StepperMotor => true,
                        _ => await SendPortOutput_ValueAsync(change.Key, value, token),
                    };

                    if (!result)
                    {
                        return false;
                    }
                }

                // stepper channels are independent of the batch, so commit regardless of their result
                _outputValues.Commit();
                return stepperOk;
            }
            catch
            {
                return false;
            }
        }

        protected override bool TryProcessMessageData(byte messageType, ReadOnlySpan<byte> data)
        {
            switch (messageType)
            {
                case MESSAGE_TYPE_OUTPUT_COMMAND_FEEDBACK: // Port output command feedback
                    // PORT_PLAYVM completion feedback (0x82) signals calibration finished
                    if (data.Length >= 5 && data[3] == PORT_PLAYVM && (data[4] & 0x02) != 0)
                    {
                        Dump("Output command feedback", data);
                        _playVmCalibrationTcs?.TrySetResult(true);
                        return true;
                    }
                    break;
            }
            return base.TryProcessMessageData(messageType, data);
        }

        private async ValueTask<bool> SetupChannelForPortInformationAsync(int channel, CancellationToken token)
        {
            try
            {
                var portId = GetPortId(channel);

                if (_applyPlayVmMode)
                {
                    // setup channel to report Mode 3: GOPOS (Absolute Position)
                    var inputFormatForAbsAngle = BuildPortInputFormatSetup(portId, PORT_MODE_3);
                    await WriteAsync(inputFormatForAbsAngle, token);
                    await Task.Delay(300, token);
                    return true;
                }

                // setup channel to for Mode 3: GOPOS (Absolute Position), but no notifications
                var inputFormatForAbsAngleDisabled = BuildPortInputFormatSetup(portId, PORT_MODE_3, notification: PORT_VALUE_NOTIFICATION_DISABLED);
                await WriteAsync(inputFormatForAbsAngleDisabled, token);
                await Task.Delay(50, token);

                // query current GOPOS
                ChannelAbsPositions.ConsumeUpdate(channel); // clear existing value
                await WriteAsync([0x05, 0x00, MESSAGE_TYPE_PORT_INFORMATION_REQUEST, portId, 0x00], token);
                await AwaitPositionChangeAsync(() => ChannelAbsPositions.Get(channel),
                    TimeSpan.FromMilliseconds(250), token);

                // setup channel to report POS position regularly
                ChannelRelativePositions.ConsumeUpdate(channel); // clear existing value
                var inputFormatForRelAngle = BuildPortInputFormatSetup(portId, PORT_MODE_2);
                await WriteAsync(inputFormatForRelAngle, token);
                await Task.Delay(50, token);

                // explicitly request current POS value to guarantee an initial notification
                await WriteAsync([0x05, 0x00, MESSAGE_TYPE_PORT_INFORMATION_REQUEST, portId, 0x00], token);
                await AwaitPositionChangeAsync(() => ChannelRelativePositions.Get(channel),
                    TimeSpan.FromMilliseconds(250), token);

                // need to recalculate zero angle to support ABS POS commands
                _calibratedZeroAngles[channel] = CalculateCalibratedTarget(channel);

                return true;

                int CalculateCalibratedTarget(int channel, int targetBaseAngle = 0)
                {
                    int currentGopos = GetAbsPosition(channel);           // True physical angle (e.g., 90)
                    var position = ChannelRelativePositions.Get(channel); // Accumulated hub angle (e.g., 1080)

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
                if (_applyPlayVmMode)
                {
                    // reset servo via PLAYVM
                    // PLAYVM cmd supports only servo on C channel
                    var servoCmd = BuildPortOutput_PlayVm(servoValue: baseAngle, vmCmd: PLAYVM_COMMAND);
                    await WriteAsync(servoCmd, token: token);
                    await Task.Delay(100, token);

                    // set up completion waiter before sending calibrate to avoid the race where
                    // feedback arrives before we start waiting
                    _playVmCalibrationTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

                    // do calibration
                    var calibrateCmd = BuildPortOutput_PlayVm(servoValue: baseAngle, vmCmd: PLAYVM_CALIBRATE_STEERING);
                    await WriteAsync(calibrateCmd, token: token);

                    // wait for the hub's completion feedback
                    try
                    {
                        await _playVmCalibrationTcs.Task.WaitAsync(TimeSpan.FromSeconds(4), token);
                        Dump("Command feedback: PLAYVM", ChannelAbsPositions.Get(channel));
                    }
                    catch (TimeoutException)
                    {
                        // hub did not respond in time, fall back to a short safety delay
                        await Task.Delay(500, token);
                    }
                    finally
                    {
                        _playVmCalibrationTcs = null;
                    }
                    // Wait for position to stabilize before allowing the output loop to start
                    await AwaitStablePositionAsync(() => ChannelAbsPositions.Get(channel), TimeSpan.FromSeconds(4), token);
                    Dump("Reset Servo", ChannelAbsPositions.Get(channel));
                }
                else
                {
                    // use simple Goto ABS position
                    var portId = GetPortId(channel);
                    var angle = _calibratedZeroAngles[channel] + baseAngle;
                    var servoCmd = BuildPortOutput_GotoAbsPosition(portId, angle, servoSpeed: 0x28);
                    await WriteAsync(servoCmd, token: token);

                    // Wait for position to stabilize before allowing the output loop to start
                    await AwaitStablePositionAsync(() => ChannelRelativePositions.Get(channel), TimeSpan.FromSeconds(2), token);
                    Dump("Reset Servo", ChannelRelativePositions.Get(channel));
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private async ValueTask<bool> SendPlayVmOutputValueAsync(CancellationToken token)
        {
            try
            {
                bool braking, brakePending;
                lock (_playVmLock)
                {
                    braking = _playVmBraking;
                    brakePending = _playVmBrakePending;
                }

                if (braking)
                {
                    if (brakePending)
                    {
                        // dedicated brake frame - hub ignores steering while braking
                        var brakeCmd = BuildPortOutput_PlayVm(0, 0, PLAYVM_BRAKE | PLAYVM_LIGHTS_OFF_OFF);
                        if (!await WriteAsync(brakeCmd, token))
                        {
                            // still pending -> retried next iteration unless released meanwhile
                            await DelayAsync(token);
                            return false;
                        }

                        lock (_playVmLock)
                        {
                            _playVmBrakePending = false;
                        }
                    }

                    // hold the brake: any normal drive frame would release it
                    return true;
                }

                if (_playVmValues.TryGetValues(out var values))
                {
                    var maxServoAngle = GetMaxServoAngle(CHANNEL_C);
                    var speed = ToByte(values[PLAYVM_CHANNEL_DRIVE]);
                    var servoValue = maxServoAngle * (int)values[PLAYVM_CHANNEL_STEER] / 100;
                    var playVmCmd = BuildPortOutput_PlayVm(speed, servoValue, PLAYVM_LIGHTS_OFF_OFF);

                    if (!await WriteAsync(playVmCmd, token))
                    {
                        await DelayAsync(token);
                        return false;
                    }

                    // commit when successfully sent
                    _playVmValues.Commit();
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private ValueTask<bool> SendPortOutput_6LedAsync(int ledIndex, byte value, CancellationToken token)
            => SendPortOutput_6LedMaskAsync(ToByte(1 << ledIndex), value, token);

        private ValueTask<bool> SendPortOutput_6LedMaskAsync(byte lightMask, byte value, CancellationToken token)
        {
            var cmd = BuildPortOutput_LedMask(PORT_6LEDS, PORT_MODE_0, lightMask, value);
            return WriteAsync(cmd, token);
        }

        private ValueTask<bool> SendPortOutput_ValueAsync(int channel, byte value, CancellationToken token)
        {
            byte[] cmd = [8, 0x00, PORT_OUTPUT_COMMAND, GetPortId(channel), FEEDBACK_ACTION_BOTH, PORT_OUTPUT_SUBCOMMAND_WRITE_DIRECT, 0x00, value];
            return WriteAsync(cmd, token);
        }

        private ValueTask<bool> SendPortOutput_ServoAsync(int channel, Half value, CancellationToken token)
        {
            var portId = GetPortId(channel);
            // in non PLAYVM mode, need to apply calibrated base angle as offset to reach correct position
            var servoAngle = (int)value * GetMaxServoAngle(channel) / 100;
            var absPosition = _calibratedZeroAngles[channel] + ChannelConfigs.Get(channel).ServoBaseAngle + servoAngle;
            var cmd = BuildPortOutput_GotoAbsPosition(portId, absPosition, servoSpeed: 50);
            return WriteAsync(cmd, token);
        }

        private async ValueTask<(bool Success, bool Sent)> SendStepperOutputsAsync(CancellationToken token)
        {
            bool success = true;
            bool sent = false;

            for (int channel = CHANNEL_A; channel <= CHANNEL_C; channel++)
            {
                if (GetOutputType(channel) != ChannelOutputType.StepperMotor)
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

            return (success, sent);
        }

        private async ValueTask<bool> SendPortOutput_StepperAsync(int channel, int steps, CancellationToken token)
        {
            var targetPosition = _calibratedZeroAngles[channel]
                + steps * ChannelConfigs.Get(channel).StepperAngle;

            var portId = GetPortId(channel);
            var servoSpeed = channel == CHANNEL_C ? (byte)50 : (byte)30;
            var cmd = BuildPortOutput_GotoAbsPosition(portId, targetPosition, servoSpeed);

            return await WriteAsync(cmd, token);
        }

        private async ValueTask<bool> SendAllOutputValuesAsync(Half value, CancellationToken token)
        {
            var rawValue = ToByte(value);
            // all LEDs at once
            var result = await SendPortOutput_6LedMaskAsync(PORT_6LEDS_ALL_LIGHTS, rawValue, token);

            // A, B, C channels
            foreach (var channel in new[] { CHANNEL_A, CHANNEL_B, CHANNEL_C })
            {
                var outputType = GetOutputType(channel);
                result = result && await (outputType switch
                {
                    ChannelOutputType.ServoMotor => SendPortOutput_ServoAsync(channel, value, token),
                    ChannelOutputType.StepperMotor => ValueTask.FromResult(true), // handled separately
                    _ => SendPortOutput_ValueAsync(channel, rawValue, token),
                });

            }

            return result;
        }
    }
}

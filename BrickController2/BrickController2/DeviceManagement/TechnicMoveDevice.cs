using BrickController2.CreationManagement;
using BrickController2.DeviceManagement.IO;
using BrickController2.PlatformServices.BluetoothLE;
using BrickController2.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using static BrickController2.Protocols.LegoWirelessProtocol;

namespace BrickController2.DeviceManagement.Lego
{
    internal partial class TechnicMoveDevice : WirelessProtocolBasedDevice
    {
        public const int CHANNEL_VM = 12; // artificial channel to mimic combined AB ports in PLAYVM

        private const int CHANNEL_A = 0;
        private const int CHANNEL_B = 1;
        private const int CHANNEL_C = 2;
        private const int CHANNEL_1 = 3; // Light #1
        private const int CHANNEL_6 = 8; // Light #6
        private const string EnablePlayVmSettingName = "PlayVmEnabled";

        private readonly OutputValuesGroup<Half> _outputValues = new(9);

        private IModeExecutor _mode;
        private int _connecting;

        public TechnicMoveDevice(string name,
            string address,
            IEnumerable<NamedSetting> settings,
            IDeviceRepository deviceRepository,
            IBluetoothLEService bleService)
            : base(name, address, deviceRepository, bleService)
        {
            // apply value (if any) or TRUE by default
            SetSettingValue(EnablePlayVmSettingName, settings, true);
            _mode = new StandardExecutor(this);
        }

        public override DeviceType DeviceType => DeviceType.TechnicMove;
        public override int NumberOfChannels => 9;

        public bool EnablePlayVmMode => GetSettingValue(EnablePlayVmSettingName, true);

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

        public override async Task<DeviceConnectionResult> ConnectAsync(bool reconnect, Action<Device> onDeviceDisconnected, IEnumerable<ChannelConfiguration> channelConfigurations, bool startOutputProcessing, bool requestDeviceInformation, CancellationToken token)
        {
            // concurrent connection attempts must not replace the mode of a running session
            if (Interlocked.Exchange(ref _connecting, 1) != 0)
            {
                return DeviceConnectionResult.Error;
            }

            try
            {
                if (DeviceState != DeviceState.Disconnected || token.IsCancellationRequested)
                {
                    return DeviceConnectionResult.Error;
                }

                // autodetect PLAYVM mode for A / B channels (as testing page should not be affected)
                var configs = channelConfigurations.ToArray();
                var applyPlayVmMode = startOutputProcessing && EnablePlayVmMode &&
                    configs.Any(c => c.Channel == CHANNEL_VM || (c.Channel == CHANNEL_C && c.ChannelOutputType == ChannelOutputType.ServoMotor));

                // fresh executor per session, selected before notifications can arrive
                _mode = applyPlayVmMode ? new PlayVmExecutor(this) : new StandardExecutor(this);

                return await base.ConnectAsync(reconnect, onDeviceDisconnected, configs, startOutputProcessing, requestDeviceInformation, token);
            }
            finally
            {
                Volatile.Write(ref _connecting, 0);
            }
        }

        public override void SetOutput(int channel, float value)
        {
            var validatedValue = CutOutputValue(value);
            var rawValue = (Half)(100 * validatedValue);

            if (channel is >= CHANNEL_1 and <= CHANNEL_6)
            {
                // Light channels 1 - 6 require absolute value
                _outputValues.SetOutput(channel, Half.Abs(rawValue));
            }
            else
            {
                // A+B virtual channel for PLAYVM, A, B or C (incl. stepper) are handled by the active mode
                _mode.SetOutput(channel == CHANNEL_VM ? channel : CheckChannel(channel), rawValue);
            }
        }

        public override Task ResetOutputAsync(int channel, float value, CancellationToken token)
            => _mode.ResetAsync(CheckChannel(channel), value, token);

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

        public override Task DisconnectAsync()
        {
            // pending PLAYVM waits must not block the disconnection
            if (_mode is PlayVmExecutor playVm)
            {
                playVm.Cancel();
            }

            return base.DisconnectAsync();
        }

        protected override async ValueTask BeforeDisconnectAsync(CancellationToken token)
        {
            try
            {
                await _mode.CleanupAsync(token);
            }
            finally
            {
                // reset notifications (if possible)
                await base.BeforeDisconnectAsync(token).AsTask().WaitAsync(token);
            }
        }

        protected override void BeforeDisconnectCleanup()
        {
            _mode = new StandardExecutor(this);
            base.BeforeDisconnectCleanup();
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
                var color = _mode is PlayVmExecutor ? HUB_LED_COLOR_MAGENTA : HUB_LED_COLOR_WHITE;
                var ledCmd = BuildPortOutput_DirectMode(PORT_HUB_LED, HUB_LED_MODE_COLOR, color);
                await WriteAsync(ledCmd, token: token);
                await DelayAsync(token);

                // switch lights off
                var result = await SendPortOutput_6LedMaskAsync(PORT_6LEDS_ALL_LIGHTS, 0x00, token);
                await DelayAsync(token);

                // port configuration and mode specific setup
                return await _mode.SetupAsync(token) && result;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return false;
            }
        }

        protected override void ResetOutputValues()
        {
            base.ResetOutputValues();

            // mode specific values: PLAYVM clears lights to suppress initial burst, standard initializes all channels
            _mode.ResetValues();
        }

        protected override Action? GetLinkLostHandler() => _mode is PlayVmExecutor playVm ? playVm.LinkLost : null;

        protected override Action<Guid, byte[]?> GetNotificationHandler()
        {
            // bound to the session mode, notifications of a previous session are ignored
            var mode = _mode;
            return (id, data) =>
            {
                if (mode != _mode || data is not { Length: >= 4 } || id != CharacteristicUuid)
                {
                    return;
                }

                mode.Observe(data);
                OnCharacteristicChanged(id, data);
            };
        }

        protected override async Task<bool> SendOutputValuesAsync(CancellationToken token)
        {
            try
            {
                // PLAYVM and stepper are mutually exclusive as stepper requires PLAYVM mode to be disabled
                var outputs = await _mode.SendAsync(token);
                if (!outputs.Success && _mode is PlayVmExecutor)
                {
                    return false;
                }

                // process changes for other channels as it's a light or a classic drive
                if (!_outputValues.TryGetChanges(out var changes))
                {
                    return outputs.Success && outputs.Sent;
                }

                foreach (KeyValuePair<int, Half> change in changes)
                {
                    var value = ToByte(change.Value);

                    var result = change.Key switch
                    {
                        // Light channels 1 - 6 require absolute value
                        >= CHANNEL_1 and <= CHANNEL_6 => await SendPortOutput_6LedAsync(ledIndex: change.Key - CHANNEL_1, value, token),
                        // all channels command - use original value
                        int.MaxValue => await SendAllOutputValuesAsync(change.Value, token),
                        // A, B, C channels - servo, stepper or a classic drive according to the active mode
                        _ => await _mode.SendMotorAsync(change.Key, change.Value, token),
                    };

                    if (!result)
                    {
                        return false;
                    }
                }

                // stepper channels are independent of the batch, so commit regardless of their result
                _outputValues.Commit();
                return outputs.Success;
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
            => WriteAsync([8, 0, PORT_OUTPUT_COMMAND, GetPortId(channel), FEEDBACK_ACTION_BOTH, PORT_OUTPUT_SUBCOMMAND_WRITE_DIRECT, 0, value], token);

        private async ValueTask<bool> SendAllOutputValuesAsync(Half value, CancellationToken token)
        {
            var result = await SendPortOutput_6LedMaskAsync(PORT_6LEDS_ALL_LIGHTS, ToByte(value), token);
            for (int channel = CHANNEL_A; channel <= CHANNEL_C; channel++)
            {
                result = await _mode.SendMotorAsync(channel, value, token) && result;
            }

            return result;
        }
    }
}

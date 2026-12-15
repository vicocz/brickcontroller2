using BrickController2.CreationManagement;
using BrickController2.DeviceManagement.IO;
using BrickController2.DeviceManagement.Lego;
using BrickController2.PlatformServices.BluetoothLE;
using BrickController2.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using static BrickController2.Protocols.LegoWirelessProtocol;

namespace BrickController2.DeviceManagement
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

        // lights (and drive channels in standard mode) shared by both modes
        private readonly OutputValuesGroup<Half> _outputValues = new(9);

        // mode specific behavior, selected per connection
        private IModeExecutor _executor;

        public TechnicMoveDevice(string name,
            string address,
            IEnumerable<NamedSetting> settings,
            IDeviceRepository deviceRepository,
            IBluetoothLEService bleService)
            : base(name, address, deviceRepository, bleService)
        {
            // apply value (if any) or TRUE by default
            SetSettingValue(EnablePlayVmSettingName, settings, true);
            _executor = new StandardExecutor(this);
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

        public override Task<DeviceConnectionResult> ConnectAsync(bool reconnect, Action<Device> onDeviceDisconnected, IEnumerable<ChannelConfiguration> channelConfigurations, bool startOutputProcessing, bool requestDeviceInformation, CancellationToken token)
        {
            // autodetect PLAYVM mode for A / B channels (as testing page should not be affected)
            var applyPlayVmMode = startOutputProcessing && EnablePlayVmMode &&
                channelConfigurations.Any(c => c.Channel == CHANNEL_VM || (c.Channel == CHANNEL_C && c.ChannelOutputType == ChannelOutputType.ServoMotor));

            _executor = applyPlayVmMode ? new PlayVmExecutor(this) : new StandardExecutor(this);

            return base.ConnectAsync(reconnect, onDeviceDisconnected, channelConfigurations, startOutputProcessing, requestDeviceInformation, token);
        }

        public override void SetOutput(int channel, float value)
        {
            var validatedValue = CutOutputValue(value);
            var rawValue = (Half)(100 * validatedValue);

            if (_executor.TrySetOutput(channel, rawValue))
            {
                return;
            }

            _ = channel switch
            {
                // Light channels 1 - 6 require absolute value
                >= CHANNEL_1 and <= CHANNEL_6 => _outputValues.SetOutput(channel, Half.Abs(rawValue)),
                // rest of ports: such as A, B or C when not handled by the mode - use value as is
                _ => _outputValues.SetOutput(CheckChannel(channel), rawValue)
            };
        }

        public override Task ResetOutputAsync(int channel, float value, CancellationToken token)
        {
            CheckChannel(channel);

            var baseAngle = Convert.ToInt32(value * 180);
            return _executor.ResetOutputAsync(channel, baseAngle, token);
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
            try
            {
                await _executor.CleanupAsync(token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Diagnostics.Logs.Dump("Mode cleanup failed", ex);
            }
            finally
            {
                await base.BeforeDisconnectAsync(token);
            }
        }

        protected override void BeforeDisconnectCleanup()
        {
            base.BeforeDisconnectCleanup();
            _executor.ResetSession();
        }

        protected override async Task<bool> AfterConnectSetupAsync(bool requestDeviceInformation, CancellationToken token)
        {
            try
            {
                // wait until ports finish communicating with the hub
                await AwaitPeripheralsAttachedAsync(TimeSpan.FromSeconds(1), token);

                if (!await _executor.InitializeAsync(token))
                {
                    return false;
                }

                if (requestDeviceInformation)
                {
                    await RequestHubPropertiesAsync(token);
                }

                // hub LED (first write, may be rejected until the link is encrypted by OS pairing / bonding)
                var ledCmd = BuildPortOutput_DirectMode(PORT_HUB_LED, HUB_LED_MODE_COLOR, _executor.HubLedColor);
                await WriteWithRetryAsync(ledCmd, TimeSpan.FromSeconds(20), token);
                await DelayAsync(token);

                // switch lights off
                var lightOffCmd = BuildPortOutput_PlayVm(vmCmd: PLAYVM_LIGHTS_OFF_OFF);
                await WriteAsync(lightOffCmd, token: token);
                var result = await SendPortOutput_6LedMaskAsync(PORT_6LEDS_ALL_LIGHTS, 0x00, token);
                await DelayAsync(token);

                // port configuration
                if (!await _executor.ConfigurePortsAsync(token))
                {
                    return false;
                }

                return result;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return false;
            }
        }

        protected override void ResetOutputValues()
        {
            base.ResetOutputValues();
            _executor.ResetOutputValues();
        }

        protected override void InitializeChannelInfo()
        {
            base.InitializeChannelInfo();
            _executor.ResetSession();
        }

        protected override async Task<bool> SendOutputValuesAsync(CancellationToken token)
        {
            try
            {
                var modeResult = await _executor.SendModeOutputsAsync(token);
                if (modeResult.Abort)
                {
                    return false;
                }

                // process changes for other channels as it's a light or a classic drive
                if (!_outputValues.TryGetChanges(out var changes))
                {
                    return modeResult.Success && modeResult.Sent;
                }

                foreach (KeyValuePair<int, Half> change in changes)
                {
                    var result = change.Key switch
                    {
                        // Light channels 1 - 6 require absolute value
                        >= CHANNEL_1 and <= CHANNEL_6 => await SendPortOutput_6LedAsync(ledIndex: change.Key - CHANNEL_1, ToByte(change.Value), token),
                        // all channels command - use original value
                        int.MaxValue => await SendAllOutputValuesAsync(change.Value, token),
                        // A, B, C channels depend on the mode
                        <= CHANNEL_C => await _executor.SendChannelOutputAsync(change.Key, change.Value, token),
                        _ => await SendPortOutput_ValueAsync(change.Key, ToByte(change.Value), token),
                    };

                    if (!result)
                    {
                        return false;
                    }
                }

                // mode specific channels are independent of the batch, so commit regardless of their result
                _outputValues.Commit();
                return modeResult.Success;
            }
            catch
            {
                return false;
            }
        }

        protected override bool TryProcessMessageData(byte messageType, ReadOnlySpan<byte> data)
            => _executor.TryProcessMessageData(messageType, data)
                || base.TryProcessMessageData(messageType, data);

        private async Task<bool> WriteWithRetryAsync(byte[] command, TimeSpan timeout, CancellationToken token)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                if (await WriteAsync(command, token))
                {
                    return true;
                }

                if (DateTime.UtcNow >= deadline)
                {
                    return false;
                }
                await Task.Delay(500, token);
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

        private async ValueTask<bool> SendAllOutputValuesAsync(Half value, CancellationToken token)
        {
            // all LEDs at once
            var result = await SendPortOutput_6LedMaskAsync(PORT_6LEDS_ALL_LIGHTS, ToByte(value), token);

            // A, B, C channels
            foreach (var channel in new[] { CHANNEL_A, CHANNEL_B, CHANNEL_C })
            {
                result = result && await _executor.SendChannelOutputAsync(channel, value, token);
            }

            return result;
        }
    }
}

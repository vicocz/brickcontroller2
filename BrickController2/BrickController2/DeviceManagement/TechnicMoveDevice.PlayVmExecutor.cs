using BrickController2.CreationManagement;
using BrickController2.DeviceManagement.IO;
using BrickController2.Protocols;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using static BrickController2.Diagnostics.Logs;
using static BrickController2.Protocols.LegoWirelessProtocol;

namespace BrickController2.DeviceManagement;

internal partial class TechnicMoveDevice
{
    /// <summary>
    /// PLAYVM mode: drive (A+B) and steering (C) are inputs of the VM running on port 0x36.
    /// </summary>
    private sealed class PlayVmExecutor(TechnicMoveDevice device) : IModeExecutor
    {
        private const int CHANNEL_DRIVE = 0;
        private const int CHANNEL_STEER = 1;

        private readonly OutputValuesGroup<Half> _values = new(2);

        // session state (guarded by _sync), updated from BLE notifications
        private readonly object _sync = new();
        private readonly List<PlayVmState> _history = [];
        private readonly SemaphoreSlim _writeLock = new(1, 1);
        private bool _attached;
        private TaskCompletionSource _signal = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public byte HubLedColor => HUB_LED_COLOR_MAGENTA;

        public async Task<bool> InitializeAsync(CancellationToken token)
        {
            if (!await WaitAsync(() => _attached, TimeSpan.FromSeconds(3), token))
            {
                Dump("PLAYVM: port not attached");
                return false;
            }

            // the first write may be rejected until the link is encrypted (OS pairing / bonding), retry for a while
            if (!await device.WriteWithRetryAsync(BuildPlayVmStateSubscribe(), TimeSpan.FromSeconds(20), token))
            {
                Dump("PLAYVM: subscribe failed");
                return false;
            }

            // always restart the VM so it is in a known state, then arm it
            if (!await SendLifecycleAsync("stop", PlayVmStop, PlayVmState.Stopped, token) ||
                !await SendLifecycleAsync("start", PlayVmStart, PlayVmState.Running, token))
            {
                return false;
            }

            if (!await device.WriteAsync(PlayVmArm, token))
            {
                Dump("PLAYVM arm: write failed");
                return false;
            }
            await Task.Delay(100, token);

            var channelC = device.ChannelConfigs.Get(CHANNEL_C);
            var baseAngle = channelC.OutputType == ChannelOutputType.ServoMotor ? channelC.ServoBaseAngle : 0;
            return await CalibrateAsync(baseAngle, token);
        }

        public Task<bool> ConfigurePortsAsync(CancellationToken token)
            // steering already calibrated as part of PLAYVM initialization
            => Task.FromResult(true);

        public async ValueTask CleanupAsync(CancellationToken token)
        {
            bool vmUsable;
            lock (_sync)
            {
                vmUsable = _history.Count > 0 && _history[^1] is PlayVmState.Running or PlayVmState.Executing;
            }

            if (vmUsable)
            {
                // neutral drive & steering
                await device.WriteNoResponseAsync(BuildPortOutput_PlayVm(), token: token);
                await TechnicMoveDevice.DelayAsync(token);
            }

            // reset hub LED
            var ledCmd = BuildPortOutput_DirectMode(PORT_HUB_LED, HUB_LED_MODE_COLOR, HUB_LED_COLOR_WHITE);
            await device.WriteNoResponseAsync(ledCmd, token: token);
            await TechnicMoveDevice.DelayAsync(token);

            // let the hub release the VM and end the session on its own terms
            await device.WriteNoResponseAsync(HubActionDisconnect, token: token);
        }

        public void ResetSession()
        {
            lock (_sync)
            {
                _attached = false;
                _history.Clear();
                Signal();
            }
        }

        public void ResetOutputValues()
        {
            _values.Initialize();
            // output values - clear always lights - suppress initial burst to avoid flooding the hub
            device._outputValues.Clear();
        }

        public bool TrySetOutput(int channel, Half value)
        {
            switch (channel)
            {
                // A+B virtual channel
                case CHANNEL_VM:
                    _values.SetOutput(CHANNEL_DRIVE, value);
                    return true;
                case CHANNEL_C:
                    _values.SetOutput(CHANNEL_STEER, value);
                    return true;
                default:
                    return false;
            }
        }

        public async Task ResetOutputAsync(int channel, int baseAngle, CancellationToken token)
            // PLAYVM cmd supports only servo on C channel
            => await CalibrateAsync(baseAngle, token);

        public async ValueTask<ModeOutputs> SendModeOutputsAsync(CancellationToken token)
        {
            try
            {
                if (_values.TryGetValues(out var values))
                {
                    var maxServoAngle = device.GetMaxServoAngle(CHANNEL_C);
                    var speed = ToByte(values[CHANNEL_DRIVE]);
                    var servoValue = maxServoAngle * (int)values[CHANNEL_STEER] / 100;
                    var playVmCmd = BuildPortOutput_PlayVm(speed, servoValue);

                    await _writeLock.WaitAsync(token);
                    bool sent;
                    try
                    {
                        sent = await device.WriteAsync(playVmCmd, token);
                    }
                    finally
                    {
                        _writeLock.Release();
                    }

                    if (!sent)
                    {
                        await TechnicMoveDevice.DelayAsync(token);
                        return new ModeOutputs(Abort: true, Success: false, Sent: false);
                    }

                    // commit when successfully sent
                    _values.Commit();
                }
                return new ModeOutputs(Abort: false, Success: true, Sent: false);
            }
            catch
            {
                return new ModeOutputs(Abort: true, Success: false, Sent: false);
            }
        }

        public ValueTask<bool> SendChannelOutputAsync(int channel, Half value, CancellationToken token)
            // steering servo is driven by the VM only
            => device.GetOutputType(channel) == ChannelOutputType.ServoMotor
                ? ValueTask.FromResult(true)
                : device.SendPortOutput_ValueAsync(channel, ToByte(value), token);

        public bool TryProcessMessageData(byte messageType, ReadOnlySpan<byte> data)
        {
            switch (messageType)
            {
                case MESSAGE_TYPE_HUB_ATTACHED_IO when data.Length >= 5 && data[3] == PORT_PLAYVM:
                    Dump("PLAYVM attached I/O", data);
                    lock (_sync)
                    {
                        _attached = data[4] switch
                        {
                            HUB_EVENT_ATTACHED or HUB_EVENT_ATTACHED_VIRTUAL => data.Length < 7 || ToUInt16(data.Slice(5)) == PLAYVM_IO_TYPE,
                            _ => false
                        };
                        if (!_attached)
                        {
                            _history.Clear();
                        }
                        Signal();
                    }
                    return true;

                case MESSAGE_TYPE_PORT_VALUE when TryParsePlayVmState(data, out var vmState):
                    Dump("PLAYVM state", data);
                    lock (_sync)
                    {
                        _history.Add(vmState);
                        Signal();
                    }
                    return true;
            }
            return false;
        }

        // must be called under _sync
        private void Signal()
        {
            var previous = _signal;
            _signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            previous.TrySetResult();
        }

        // condition is evaluated under _sync; returns false on timeout, throws when token is cancelled
        private async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout, CancellationToken token)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeoutCts.CancelAfter(timeout);

            while (true)
            {
                Task signal;
                lock (_sync)
                {
                    if (condition())
                    {
                        return true;
                    }
                    signal = _signal.Task;
                }

                try
                {
                    await signal.WaitAsync(timeoutCts.Token);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    return false;
                }
            }
        }

        private int Mark()
        {
            lock (_sync)
            {
                return _history.Count;
            }
        }

        // evaluated under _sync
        private bool SawAfter(int mark, PlayVmState state)
            => _attached && _history.Skip(mark).Contains(state);

        // evaluated under _sync
        private bool SawExecutedThenRunningAfter(int mark)
        {
            var seenExecuting = false;
            foreach (var state in _history.Skip(mark))
            {
                if (state == PlayVmState.Executing)
                {
                    seenExecuting = true;
                }
                else if (state == PlayVmState.Running && seenExecuting)
                {
                    return true;
                }
            }
            return false;
        }

        private async Task<bool> SendLifecycleAsync(string stage, byte[] command, PlayVmState expected, CancellationToken token)
        {
            var mark = Mark();

            if (!await device.WriteAsync(command, token))
            {
                Dump($"PLAYVM {stage}: write failed");
                return false;
            }

            await Task.Delay(100, token);
            // an unchanged state is not notified, so ask for the current one explicitly
            if (!await device.WriteAsync(PlayVmStateRequest, token))
            {
                Dump($"PLAYVM {stage}: state request failed");
                return false;
            }

            if (!await WaitAsync(() => SawAfter(mark, expected), TimeSpan.FromSeconds(3), token))
            {
                Dump($"PLAYVM {stage}: timeout waiting for {expected}");
                return false;
            }
            return true;
        }

        private async Task<bool> CalibrateAsync(int baseAngle, CancellationToken token)
        {
            await _writeLock.WaitAsync(token);
            try
            {
                var servoCmd = BuildPortOutput_PlayVm(servoValue: baseAngle, vmCmd: PLAYVM_COMMAND);
                if (!await device.WriteAsync(servoCmd, token))
                {
                    Dump("PLAYVM calibration: write failed");
                    return false;
                }
                await Task.Delay(100, token);

                var mark = Mark();
                var calibrateCmd = BuildPortOutput_PlayVm(servoValue: baseAngle, vmCmd: PLAYVM_CALIBRATE_STEERING);
                if (!await device.WriteAsync(calibrateCmd, token))
                {
                    Dump("PLAYVM calibration: write failed");
                    return false;
                }

                if (!await WaitAsync(() => SawExecutedThenRunningAfter(mark), TimeSpan.FromSeconds(8), token))
                {
                    Dump("PLAYVM calibration: timeout waiting for Executing -> Running");
                    return false;
                }
                return true;
            }
            finally
            {
                _writeLock.Release();
            }
        }
    }
}

using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using static BrickController2.Protocols.LegoWirelessProtocol;

namespace BrickController2.DeviceManagement.Lego;

internal partial class TechnicMoveDevice
{
    /// <summary>
    /// PLAYVM mode: A + B channels are driven together as a virtual channel (<see cref="CHANNEL_VM"/>), C channel is a steering servo.
    /// </summary>
    private sealed class PlayVmExecutor(TechnicMoveDevice device) : IModeExecutor
    {
        private int _speed;
        private int _steering;
        private (int Speed, int Angle)? _lastDrive;
        private long _nextRefresh;
        private readonly CancellationTokenSource _session = new();
        private readonly TaskCompletionSource _attached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Lock _sync = new();
        private readonly SemaphoreSlim _writes = new(1, 1);
        private bool _calibrated;
        private Action<PlayVmState>? _observe;
        private volatile bool _usable;
        private volatile bool _lost;

        public void Cancel() => _session.Cancel();

        public void LinkLost()
        {
            _lost = true;
            _session.Cancel();
        }

        public void SetOutput(int channel, Half value)
        {
            lock (_sync)
            {
                if (channel == CHANNEL_VM)
                {
                    // store A+B virtual channel for PLAYVM
                    _speed = (int)value;
                }
                else if (channel == CHANNEL_C)
                {
                    // steering servo value
                    _steering = (int)value;
                }
                else
                {
                    device._outputValues.SetOutput(channel, value);
                }
            }
        }

        public void ResetValues()
        {
            lock (_sync)
            {
                _speed = 0;
                _steering = 0;
            }

            // output values - clear always lights - suppress initial burst to avoid flooding the hub
            device._outputValues.Clear();
        }

        public async ValueTask<bool> SendMotorAsync(int channel, Half value, CancellationToken token)
        {
            // C channel is handled by PLAYVM
            if (channel == CHANNEL_C)
            {
                return true;
            }

            await _writes.WaitAsync(token);
            try
            {
                return _calibrated && !_session.IsCancellationRequested &&
                    await device.SendPortOutput_ValueAsync(channel, ToByte(value), token);
            }
            finally
            {
                _writes.Release();
            }
        }

        public async Task<bool> SetupAsync(CancellationToken token)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, _session.Token);
            var ct = linked.Token;
            try
            {
                // wait until the hub reports PLAYVM port as attached
                await _attached.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);

                if (!await device.WriteAsync(BuildPlayVmSubscribe(), ct) ||
                    !await ConfirmAsync(BuildPlayVmRequest(), null, ct) ||
                    !await ConfirmAsync(BuildPlayVmStop(), PlayVmState.Stopped, ct) ||
                    !await ConfirmAsync(BuildPlayVmStart(), PlayVmState.Running, ct) ||
                    !await device.WriteAsync(BuildPlayVmArm(), ct))
                {
                    return false;
                }

                _usable = true;
                return await CalibrateAsync(ct);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                return false;
            }
        }

        public void Observe(ReadOnlySpan<byte> data)
        {
            if (_session.IsCancellationRequested || data.Length < 4 || data[0] != data.Length || data[1] != 0 || data[3] != PORT_PLAYVM)
            {
                return;
            }

            if (data is [_, _, 4, _, 1, 0x59, 0, ..])
            {
                // PLAYVM port attached
                _attached.TrySetResult();
            }
            else if (data is [_, _, 4, _, 0, ..] or [_, _, 4, _, 1, _, _, ..])
            {
                // PLAYVM port detached or attached as unexpected type
                _usable = false;
                _session.Cancel();
            }
            else if (TryDecodePlayVmState(data, out var state))
            {
                lock (_sync)
                {
                    _observe?.Invoke(state);
                }

                Trace.WriteLine($"{DateTimeOffset.UtcNow:O} PLAYVM {state}");
            }
        }

        private Task<bool> ConfirmAsync(byte[] command, PlayVmState? expected, CancellationToken token)
            => ObserveWriteAsync(command, state => expected == null || state == expected, expected != null, TimeSpan.FromSeconds(5), token);

        private async Task<bool> ObserveWriteAsync(byte[] command, Func<PlayVmState, bool> matches, bool request, TimeSpan timeout, CancellationToken token)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(timeout);
            var ct = deadline.Token;
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                // set up the observer before sending the command to avoid the race where the state arrives before we start waiting
                ValueTask<bool> write;
                lock (_sync)
                {
                    ct.ThrowIfCancellationRequested();
                    _observe = state =>
                    {
                        if (matches(state))
                        {
                            done.TrySetResult();
                        }
                    };
                    write = device.WriteAsync(command, ct);
                }

                if (!await write.AsTask().WaitAsync(ct))
                {
                    return false;
                }

                if (request && !await device.WriteAsync(BuildPlayVmRequest(), ct).AsTask().WaitAsync(ct))
                {
                    return false;
                }

                await done.Task.WaitAsync(ct);
                ct.ThrowIfCancellationRequested();
                return true;
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                // hub did not respond in time
                return false;
            }
            finally
            {
                lock (_sync)
                {
                    _observe = null;
                }
            }
        }

        private async Task<bool> CalibrateAsync(CancellationToken token)
        {
            await _writes.WaitAsync(token);
            try
            {
                _calibrated = false;
                _lastDrive = null;
                token.ThrowIfCancellationRequested();

                if (!await device.WriteAsync(BuildPlayVmCalibration1(), token).AsTask().WaitAsync(token))
                {
                    return false;
                }

                // The hub can remain in Executing after the steering sweep.
                _calibrated = await ObserveWriteAsync(BuildPlayVmCalibration2(),
                    state => state == PlayVmState.Executing, false, TimeSpan.FromSeconds(8), token);

                return _calibrated;
            }
            finally
            {
                _writes.Release();
            }
        }

        public async Task ResetAsync(int channel, float value, CancellationToken token)
        {
            // PLAYVM cmd supports only servo on C channel
            if (channel != CHANNEL_C || device.DeviceState != DeviceState.Connected || !_usable)
            {
                return;
            }

            // reset servo via PLAYVM
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, _session.Token);
            if (!await CalibrateAsync(linked.Token))
            {
                throw new InvalidOperationException("PLAYVM calibration failed.");
            }
        }

        public async ValueTask<ModeOutputs> SendAsync(CancellationToken token)
        {
            await _writes.WaitAsync(token);
            try
            {
                if (!_calibrated || _session.IsCancellationRequested)
                {
                    return new(false, false);
                }

                int speed, steering;
                lock (_sync)
                {
                    (speed, steering) = (_speed, _steering);
                }

                var angle = device.GetMaxServoAngle(CHANNEL_C) * steering / 100;
                var drive = (speed, angle);
                if (_lastDrive == drive && (drive == (0, 0) || Environment.TickCount64 < _nextRefresh))
                {
                    return new(true, false);
                }

                var sent = await device.WriteAsync(BuildPlayVmDrive(speed, angle), token).AsTask().WaitAsync(token);
                if (sent)
                {
                    _lastDrive = drive;
                    _nextRefresh = Environment.TickCount64 + 500;
                }

                return new(sent, sent);
            }
            finally
            {
                _writes.Release();
            }
        }

        public async ValueTask CleanupAsync(CancellationToken token)
        {
            Cancel();
            if (_lost || device.Characteristic == null)
            {
                return;
            }

            await _writes.WaitAsync(token);
            try
            {
                // best effort in order: neutral drive, hub LED, hub disconnect
                if (_usable)
                {
                    await TryWriteAsync(BuildPlayVmDrive());
                }

                await TryWriteAsync(BuildPortOutput_DirectMode(PORT_HUB_LED, HUB_LED_MODE_COLOR, HUB_LED_COLOR_WHITE));
                await TryWriteAsync(BuildHubDisconnect());
            }
            finally
            {
                _usable = false;
                _calibrated = false;
                _writes.Release();
            }

            async Task TryWriteAsync(byte[] frame)
            {
                if (_lost || token.IsCancellationRequested)
                {
                    return;
                }

                try
                {
                    if (!await device.WriteNoResponseAsync(frame, token).AsTask().WaitAsync(token))
                    {
                        Trace.WriteLine($"PLAYVM cleanup rejected: {Convert.ToHexString(frame)}");
                    }
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"PLAYVM cleanup: {ex.Message}");
                }
            }
        }
    }
}

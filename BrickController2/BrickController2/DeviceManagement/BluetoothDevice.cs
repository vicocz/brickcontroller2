using BrickController2.PlatformServices.BluetoothLE;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BrickController2.DeviceManagement
{
    internal abstract class BluetoothDevice : Device, IBluetoothDevice
    {
        protected readonly IBluetoothLEService _bleService;

        protected IBluetoothLEDevice? _bleDevice;
        private Task? _outputTask;
        private CancellationTokenSource? _outputTaskTokenSource;

        private Action<Device>? _onDeviceDisconnected = null;
        private object? _connection;

        public BluetoothDevice(string name, string address, IDeviceRepository deviceRepository, IBluetoothLEService bleService)
            : base(name, address, deviceRepository)
        {
            _bleService = bleService;
        }

        protected abstract bool AutoConnectOnFirstConnect { get; }
        protected abstract Task<bool> ValidateServicesAsync(IEnumerable<IGattService>? services, CancellationToken token);
        protected abstract Task ProcessOutputsAsync(CancellationToken token);

        public async override Task<DeviceConnectionResult> ConnectAsync(
            bool reconnect,
            Action<Device> onDeviceDisconnected,
            IEnumerable<ChannelConfiguration> channelConfigurations,
            bool startOutputProcessing,
            bool requestDeviceInformation,
            CancellationToken token)
        {
            using (await _asyncLock.LockAsync())
            {
                if (token.IsCancellationRequested || _bleDevice != null || DeviceState != DeviceState.Disconnected)
                {
                    return DeviceConnectionResult.Error;
                }

                _onDeviceDisconnected = onDeviceDisconnected;

                try
                {
                    _bleDevice = await _bleService.GetKnownDeviceAsync(Address);
                    if (_bleDevice == null)
                    {
                        return DeviceConnectionResult.Error;
                    }

                    DeviceState = DeviceState.Connecting;
                    var connection = _connection = new object();
                    var linkLost = GetLinkLostHandler();
                    var services = await _bleDevice.ConnectAndDiscoverServicesAsync(
                        reconnect || AutoConnectOnFirstConnect,
                        GetNotificationHandler(),
                        _ =>
                        {
                            linkLost?.Invoke();
                            OnDeviceDisconnected(connection);
                        },
                        token);

                    token.ThrowIfCancellationRequested();

                    if (await ValidateServicesAsync(services, token) && 
                        await AfterConnectSetupAsync(requestDeviceInformation, token))
                    {
                        if (startOutputProcessing)
                        {
                            await StartOutputTaskAsync();
                        }

                        token.ThrowIfCancellationRequested();

                        DeviceState = DeviceState.Connected;
                        return DeviceConnectionResult.Ok;
                    }
                }
                catch (OperationCanceledException)
                {
                    await DisconnectInternalAsync();
                    return DeviceConnectionResult.Canceled;
                }
                catch (Exception)
                {
                }

                await DisconnectInternalAsync();
                return DeviceConnectionResult.Error;
            }
        }

        public override async Task DisconnectAsync()
        {
            using (await _asyncLock.LockAsync())
            {
                if (DeviceState == DeviceState.Disconnected)
                {
                    return;
                }

                await DisconnectInternalAsync();
            }
        }

        protected virtual Action? GetLinkLostHandler() => null;

        protected virtual Action<Guid, byte[]?> GetNotificationHandler() => OnCharacteristicChanged!;

        protected virtual void OnCharacteristicChanged(Guid characteristicGuid, byte[] data)
        {
        }

        protected virtual ValueTask BeforeDisconnectAsync(CancellationToken token) => ValueTask.CompletedTask;

        protected abstract void BeforeDisconnectCleanup();

        protected virtual Task<bool> AfterConnectSetupAsync(bool requestDeviceInformation, CancellationToken token)
        {
            return Task.FromResult(true);
        }

        private async Task DisconnectInternalAsync()
        {
            _connection = null;
            if (_bleDevice != null)
            {
                await StopOutputTaskAsync();
                DeviceState = DeviceState.Disconnecting;
                // handle disconnection cleanup (e.g. disable notifications)
                try
                {
                    // restrict it by 5 seconds to avoid hanging on disconnect if the device is unresponsive
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await BeforeDisconnectAsync(cts.Token);
                }
                catch
                {
                }
                // notify disconnection
                BeforeDisconnectCleanup();
                // execute native device disconnection + cleanup
                await _bleDevice.DisconnectAsync();
                _bleDevice = null;
            }
            _onDeviceDisconnected = null;

            DeviceState = DeviceState.Disconnected;
        }

        private void OnDeviceDisconnected(object connection)
        {
            Task.Run(async () =>
            {
                using (await _asyncLock.LockAsync())
                {
                    if (_connection != connection) return;
                    var disconnectedCallback = _onDeviceDisconnected;
                    await DisconnectInternalAsync();
                    // notify
                    disconnectedCallback?.Invoke(this);
                }
            });
        }

        private async Task StartOutputTaskAsync()
        {
            await StopOutputTaskAsync();

            _outputTaskTokenSource = new CancellationTokenSource();
            var token = _outputTaskTokenSource.Token;

            _outputTask = Task.Run(async () =>
            {
                try
                {
                    await ProcessOutputsAsync(token).ConfigureAwait(false);
                }
                catch
                {
                }
            });
        }

        private async Task StopOutputTaskAsync()
        {
            if (_outputTaskTokenSource != null && _outputTask != null)
            {
                _outputTaskTokenSource.Cancel();
                await _outputTask;
                _outputTaskTokenSource.Dispose();
                _outputTaskTokenSource = null;
                _outputTask = null;
            }
        }
    }
}

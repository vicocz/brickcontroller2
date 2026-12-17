using BrickController2.Helpers;
using BrickController2.PlatformServices.BluetoothLE;
using BrickController2.Windows.Extensions;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;

namespace BrickController2.Windows.PlatformServices.BluetoothLE;

public class BleDevice : IBluetoothLEDevice
{
    private const string AqsFilter = "(System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\")";
    private const string DeviceAddressPropertyKey = "System.Devices.Aep.DeviceAddress";
    // Default timeout for finding a Bluetooth LE device if not present in Windows cache
    private static readonly TimeSpan DefaultDeviceFindTimeout = TimeSpan.FromSeconds(8);

    private readonly AsyncLock _lock = new();

    private BluetoothLEDevice? _bluetoothDevice;
    private ICollection<BleGattService>? _services;

    private TaskCompletionSource<ICollection<BleGattService>?>? _connectCompletionSource;

    private Action<Guid, byte[]>? _onCharacteristicChanged;
    private Action<IBluetoothLEDevice>? _onDeviceDisconnected;

    public BleDevice(string address)
    {
        Address = address;
    }

    public string Address { get; }
    public BluetoothLEDeviceState State { get; private set; } = BluetoothLEDeviceState.Disconnected;

    public async Task<IEnumerable<IGattService>?> ConnectAndDiscoverServicesAsync(
        bool autoConnect,
        Action<Guid, byte[]?> onCharacteristicChanged,
        Action<IBluetoothLEDevice> onDeviceDisconnected,
        CancellationToken token)
    {
        using (var tokenRegistration = token.Register(async () =>
        {
            using (await _lock.LockAsync())
            {
                InternalDisconnect();
                _connectCompletionSource?.TrySetResult(null);
            }
        }))
        {
            _services = await ConnectAsync(onCharacteristicChanged, onDeviceDisconnected, token);
            return _services;
        }
    }

    private async Task<ICollection<BleGattService>?> ConnectAsync(
        Action<Guid, byte[]> onCharacteristicChanged,
        Action<IBluetoothLEDevice> onDeviceDisconnected,
        CancellationToken token)
    {
        using (await _lock.LockAsync(token))
        {
            if (State != BluetoothLEDeviceState.Disconnected)
            {
                return null;
            }
            _onCharacteristicChanged = onCharacteristicChanged;
            _onDeviceDisconnected = onDeviceDisconnected;

            State = BluetoothLEDeviceState.Connecting;

            _bluetoothDevice?.Dispose();
            _bluetoothDevice = await FindDeviceAsync(Address, DefaultDeviceFindTimeout, token);

            if (_bluetoothDevice == null)
            {
                InternalDisconnect();
                return null;
            }

            _bluetoothDevice.ConnectionStatusChanged += BluetoothDevice_ConnectionStatusChanged;

            _connectCompletionSource = new TaskCompletionSource<ICollection<BleGattService>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        // enforce connection check
        await OnConnection();

        var result = await _connectCompletionSource.Task;
        _connectCompletionSource = null;

        return result;
    }

    public async Task DisconnectAsync()
    {
        using (await _lock.LockAsync())
        {
            InternalDisconnect();
        }
    }

    private void InternalDisconnect()
    {
        _onDeviceDisconnected = null;
        _onCharacteristicChanged = null;

        if (_services != null)
        {
            foreach (var service in _services)
            {
                service.Dispose();
            }
            _services = null;
        }

        if (_bluetoothDevice != null)
        {
            _bluetoothDevice.ConnectionStatusChanged -= BluetoothDevice_ConnectionStatusChanged;
            _bluetoothDevice.Dispose();
            _bluetoothDevice = null;
        }

        State = BluetoothLEDeviceState.Disconnected;
    }

    public async Task<bool> EnableNotificationAsync(IGattCharacteristic characteristic, CancellationToken token)
    {
        using (await _lock.LockAsync(token))
        {
            if (State == BluetoothLEDeviceState.Connected &&
                characteristic is BleGattCharacteristic bleGattCharacteristic &&
                bleGattCharacteristic.CanNotify)
            {
                var enabled = await TraceGattAsync("notify", () => bleGattCharacteristic.EnableNotificationAsync(_onCharacteristicChanged!));
                Trace.WriteLine($"GATT notify: {enabled}");
                return enabled;
            }

            return false;
        }
    }

    public async Task<bool> DisableNotificationAsync(IGattCharacteristic characteristic, CancellationToken token)
    {
        using (await _lock.LockAsync(token))
        {
            if (State == BluetoothLEDeviceState.Connected &&
                characteristic is BleGattCharacteristic bleGattCharacteristic &&
                bleGattCharacteristic.CanNotify)
            {
                return await bleGattCharacteristic.DisableNotificationAsync();
            }

            return false;
        }
    }

    public async Task<bool> WriteAsync(IGattCharacteristic characteristic, byte[] data, CancellationToken token)
    {
        using (await _lock.LockAsync(token))
        {
            if (State == BluetoothLEDeviceState.Connected &&
                characteristic is BleGattCharacteristic bleGattCharacteristic)
            {

                var result = await TraceGattAsync("write", async () => await bleGattCharacteristic.WriteWithResponseAsync(data));
                if (result.Status != GattCommunicationStatus.Success)
                    Trace.WriteLine($"GATT write: {result.Status}, protocol={result.ProtocolError:X2}");
                return result.Status == GattCommunicationStatus.Success;
            }
            return false;
        }
    }

    public async Task<bool> WriteNoResponseAsync(IGattCharacteristic characteristic, byte[] data, CancellationToken token)
    {
        using (await _lock.LockAsync(token))
        {
            if (State == BluetoothLEDeviceState.Connected &&
                characteristic is BleGattCharacteristic bleGattCharacteristic)
            {
                var result = await TraceGattAsync("write without response", async () => await bleGattCharacteristic.WriteNoResponseAsync(data));
                if (result != GattCommunicationStatus.Success)
                    Trace.WriteLine($"GATT write without response: {result}");
                return result == GattCommunicationStatus.Success;
            }
            return false;
        }
    }

    public async Task<byte[]?> ReadAsync(IGattCharacteristic characteristic, CancellationToken token)
    {
        using (await _lock.LockAsync(token))
        {
            if (State == BluetoothLEDeviceState.Connected &&
                characteristic is BleGattCharacteristic bleGattCharacteristic)
            {
                var result = await bleGattCharacteristic.ReadValueAsync();

                if (result.Status == GattCommunicationStatus.Success)
                {
                    return result.Value.ToByteArray();
                }
            }
            return null;
        }
    }

    private void BluetoothDevice_ConnectionStatusChanged(BluetoothLEDevice sender, object args)
    {
        // check for a raise condition
        if (sender != _bluetoothDevice)
            return;

        // uses lock inside OnXXX methods, execution is not awaited
        switch (sender.ConnectionStatus)
        {
            case BluetoothConnectionStatus.Connected:
                _ = OnConnection();
                break;

            case BluetoothConnectionStatus.Disconnected:
                _ = OnDisconnection();
                break;
        }
    }

    private async Task OnConnection()
    {
        using (await _lock.LockAsync())
        {
            if (State == BluetoothLEDeviceState.Connecting)
            {
                State = BluetoothLEDeviceState.Discovering;

                try
                {
                    await DiscoverServices(BluetoothCacheMode.Uncached);
                }
                catch (Exception ex)
                {
                    InternalDisconnect();
                    _connectCompletionSource?.TrySetException(ex);
                }
            }
            else if (State == BluetoothLEDeviceState.Connected)
            {
                // no need to react
            }
            else
            {
                InternalDisconnect();
                _connectCompletionSource?.SetResult(null);
            }
        }
    }

    private async Task OnDisconnection()
    {
        using (await _lock.LockAsync())
        {
            switch (State)
            {
                case BluetoothLEDeviceState.Connecting:
                case BluetoothLEDeviceState.Discovering:
                    InternalDisconnect();
                    _connectCompletionSource?.SetResult(null);
                    break;

                case BluetoothLEDeviceState.Connected:

                    var onDeviceDisconnected = _onDeviceDisconnected;
                    InternalDisconnect();
                    onDeviceDisconnected?.Invoke(this);
                    break;

                default:
                    break;
            }
        }
    }

    private static async Task<T> TraceGattAsync<T>(string stage, Func<Task<T>> operation)
    {
        try
        {
            return await operation();
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"GATT {stage}: 0x{ex.HResult:X8} {ex.Message}");
            throw;
        }
    }

    private async Task<bool> DiscoverServices(BluetoothCacheMode cacheMode)
    {
        // expectation is the method is already called within lock
        if (_bluetoothDevice != null && State == BluetoothLEDeviceState.Discovering)
        {
            var services = new List<BleGattService>();

            var availabelServices = await TraceGattAsync("discovery", async () => await _bluetoothDevice.GetGattServicesAsync(cacheMode));
            Trace.WriteLine($"GATT discovery: {availabelServices.Status}, protocol={availabelServices.ProtocolError:X2}, count={availabelServices.Services?.Count}");

            if (availabelServices.Status == GattCommunicationStatus.Success)
            {
                foreach (var service in availabelServices.Services)
                {
                    var openStatus = await TraceGattAsync("open", async () => await service.OpenAsync(GattSharingMode.SharedReadAndWrite));
                    Trace.WriteLine($"GATT open {service.Uuid}: {openStatus}");

                    if (openStatus != GattOpenStatus.Success)
                    {
                        service.Dispose();
                        continue;
                    }

                    var availableCharacteristics = await TraceGattAsync("characteristics", async () => await service.GetCharacteristicsAsync(cacheMode));
                    Trace.WriteLine($"GATT characteristics {service.Uuid}: {availableCharacteristics.Status}, protocol={availableCharacteristics.ProtocolError:X2}, count={availableCharacteristics.Characteristics?.Count}");

                    if (availableCharacteristics.Status == GattCommunicationStatus.Success)
                    {
                        var characteristics = availableCharacteristics.Characteristics
                            .Select(ch => new BleGattCharacteristic(ch))
                            .ToArray();

                        services.Add(new BleGattService(service, characteristics));
                    }
                    else
                    {
                        service.Dispose();
                    }
                }
                Trace.WriteLine($"GATT retained services: {services.Count}");
                State = BluetoothLEDeviceState.Connected;
                _connectCompletionSource?.SetResult(services);
                return true;
            }
        }
        InternalDisconnect();
        _connectCompletionSource?.SetResult(null);
        return false;
    }

    private static async Task<BluetoothLEDevice?> FindDeviceAsync(string address, TimeSpan timeout, CancellationToken token)
    {
        if (address.TryParseBluetoothAddressString(out var bluetoothAddress))
        {
            // try Windows device cache first
            var device = await BluetoothLEDevice.FromBluetoothAddressAsync(bluetoothAddress);
            if (device != null)
            {
                return device;
            }
        }
        // otherwise look via watcher using AQS filter for BLE devices
        var watcher = DeviceInformation.CreateWatcher(
            AqsFilter,
            [DeviceAddressPropertyKey],
            DeviceInformationKind.AssociationEndpoint);

        var findDeviceIdSource = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        watcher.Added += (DeviceWatcher sender, DeviceInformation info) =>
        {
            // Check if the device matches the address
            if (info.Properties.TryGetValue(DeviceAddressPropertyKey, out var value))
            {
                if (value is string deviceAddress && deviceAddress.Equals(address, StringComparison.OrdinalIgnoreCase))
                {
                    findDeviceIdSource.TrySetResult(info.Id); // Found the device
                }
            }
        };

        try
        {
            watcher.Start();
            // Wait for the watcher to find the device or timeout
            await Task.WhenAny(findDeviceIdSource.Task, Task.Delay(timeout, token));
        }
        finally
        {
            watcher.Stop();
        }

        if (findDeviceIdSource.Task.IsCompletedSuccessfully)
        {
            return await BluetoothLEDevice.FromIdAsync(findDeviceIdSource.Task.Result);
        }
        return null;
    }
}
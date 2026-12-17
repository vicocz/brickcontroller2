using BrickController2.CreationManagement;
using BrickController2.DeviceManagement;
using BrickController2.DeviceManagement.Lego;
using BrickController2.PlatformServices.BluetoothLE;
using FluentAssertions;
using Moq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using static BrickController2.Protocols.LegoWirelessProtocol;

namespace BrickController2.Tests.DeviceManagement.Lego;

public class TechnicMoveDeviceTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6);
    private static readonly byte[] Attached = [7, 0, 4, 0x36, 1, 0x59, 0];
    private static readonly byte[] Running = [6, 0, 0x45, 0x36, 1, 0];
    private static readonly byte[] Stopped = [6, 0, 0x45, 0x36, 0, 1];
    private static readonly byte[] Executing = [6, 0, 0x45, 0x36, 3, 1];
    private readonly ConcurrentQueue<byte[]> _writes = new();
    private readonly List<string> _cleanup = [];
    private readonly TechnicMoveDevice _device;
    private readonly Mock<IBluetoothLEDevice> _ble = new();
    private Action<Guid, byte[]?>? _notify;
    private Action<IBluetoothLEDevice>? _lost;
    private byte[]? _attachment = Attached;
    private byte[] _state = Running;
    private byte[]? _fail;
    private bool _complete = true;
    private bool _throwOnNeutral;
    private readonly TaskCompletionSource _second = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _lights = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TechnicMoveDeviceTests()
    {
        var characteristic = Mock.Of<IGattCharacteristic>(c => c.Uuid == CharacteristicUuid);
        var service = new Mock<IGattService>();
        service.SetupGet(s => s.Uuid).Returns(ServiceUuid);
        service.SetupGet(s => s.Characteristics).Returns([characteristic]);
        _ble.Setup(b => b.ConnectAndDiscoverServicesAsync(It.IsAny<bool>(), It.IsAny<Action<Guid, byte[]?>>(),
            It.IsAny<Action<IBluetoothLEDevice>>(), It.IsAny<CancellationToken>()))
            .Callback<bool, Action<Guid, byte[]?>, Action<IBluetoothLEDevice>, CancellationToken>((_, notify, lost, _) =>
            {
                _notify = notify;
                _lost = lost;
                if (_attachment != null) Emit(_attachment);
            }).ReturnsAsync((IEnumerable<IGattService>)[service.Object]);
        _ble.Setup(b => b.EnableNotificationAsync(characteristic, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _ble.Setup(b => b.DisableNotificationAsync(characteristic, It.IsAny<CancellationToken>()))
            .Callback(() => _cleanup.Add("disable")).ReturnsAsync(true);
        _ble.Setup(b => b.DisconnectAsync()).Callback(() => _cleanup.Add("release")).Returns(Task.CompletedTask);
        _ble.Setup(b => b.WriteAsync(characteristic, It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
            .Returns((IGattCharacteristic _, byte[] frame, CancellationToken _) => Task.FromResult(Write(frame)));
        _ble.Setup(b => b.WriteNoResponseAsync(characteristic, It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
            .Returns((IGattCharacteristic _, byte[] frame, CancellationToken _) =>
            {
                _cleanup.Add(Convert.ToHexString(frame));
                if (_throwOnNeutral && frame.SequenceEqual(BuildPlayVmDrive())) throw new InvalidOperationException();
                return Task.FromResult(true);
            });
        var bluetooth = new Mock<IBluetoothLEService>();
        bluetooth.Setup(s => s.GetKnownDeviceAsync("test")).ReturnsAsync(_ble.Object);
        _device = new TechnicMoveDevice("hub", "test", [], Mock.Of<IDeviceRepository>(), bluetooth.Object);
    }

    private void Emit(byte[] frame) => _notify?.Invoke(CharacteristicUuid, frame);

    private bool Write(byte[] frame)
    {
        _writes.Enqueue(frame);
        if (_fail != null && frame.SequenceEqual(_fail)) return false;
        if (frame[3] == PORT_6LEDS) _lights.TrySetResult();
        if (frame.SequenceEqual(BuildPlayVmStop())) _state = Stopped;
        if (frame.SequenceEqual(BuildPlayVmStart())) _state = Running;
        if (frame.SequenceEqual(BuildPlayVmRequest())) Emit(_state);
        if (frame.SequenceEqual(BuildPlayVmCalibration1()))
        {
            Emit(Executing);
            Emit(Running);
        }
        if (frame.SequenceEqual(BuildPlayVmCalibration2()))
        {
            Emit([5, 0, 0x82, 0x36, 2]);
            Emit(Running);
            if (_complete)
            {
                Emit(Executing);
                Emit(Running);
            }
            _second.TrySetResult();
        }
        return true;
    }

    private Task<DeviceConnectionResult> ConnectAsync(CancellationToken token = default, bool start = true, bool steering = false)
    {
        List<ChannelConfiguration> configs = [new() { Channel = TechnicMoveDevice.CHANNEL_VM, ChannelOutputType = ChannelOutputType.NormalMotor }];
        if (steering) configs.Add(new() { Channel = 2, ChannelOutputType = ChannelOutputType.ServoMotor, MaxServoAngle = 60, ServoBaseAngle = 15 });
        return _device.ConnectAsync(false, _ => { }, configs, start, false, token);
    }

    private static async Task UntilAsync(Func<bool> ready)
    {
        using var deadline = new CancellationTokenSource(Timeout);
        while (!ready()) await Task.Delay(10, deadline.Token);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConnectAsync_DriveOnly_AlwaysRestartsAndCalibrates(bool running)
    {
        // Arrange
        _state = running ? Running : Stopped;
        if (!running) _attachment = null;
        byte[][] expected = [BuildPlayVmSubscribe(), BuildPlayVmRequest(), BuildPlayVmStop(), BuildPlayVmRequest(),
            BuildPlayVmStart(), BuildPlayVmRequest(), BuildPlayVmArm(), BuildPlayVmCalibration1(), BuildPlayVmCalibration2()];

        // Act
        var connecting = ConnectAsync();
        if (!running)
        {
            await _lights.Task.WaitAsync(Timeout);
            _writes.Should().NotContain(f => f[3] == PORT_PLAYVM);
            Emit(Attached);
        }
        var result = await connecting.WaitAsync(Timeout);
        await _device.DisconnectAsync();

        // Assert
        result.Should().Be(DeviceConnectionResult.Ok);
        _writes.Where(f => f[3] == PORT_PLAYVM).Take(expected.Length).Select(f => Convert.ToHexString(f))
            .Should().Equal(expected.Select(f => Convert.ToHexString(f)));
    }

    [Fact]
    public async Task ConnectAsync_FeedbackAndStaleExecutionOnly_TimesOutWithoutDrive()
    {
        // Arrange
        _complete = false;

        // Act
        var result = await ConnectAsync().WaitAsync(TimeSpan.FromSeconds(14));

        // Assert
        result.Should().Be(DeviceConnectionResult.Error);
        _writes.Should().NotContain(f => f.Length == 13 && f[11] == 4);
        _cleanup.Last().Should().Be("release");
    }

    [Theory]
    [InlineData("wrong type")]
    [InlineData("failed arm")]
    [InlineData("failed calibration")]
    [InlineData("cancel")]
    [InlineData("detach")]
    [InlineData("lost")]
    public async Task ConnectAsync_InterruptedSetup_NeverDrives(string reason)
    {
        // Arrange
        _complete = false;
        using var cancel = new CancellationTokenSource();
        if (reason == "wrong type") _attachment = [7, 0, 4, 0x36, 1, 0, 0x59];
        if (reason == "failed arm") _fail = BuildPlayVmArm();
        if (reason == "failed calibration") _fail = BuildPlayVmCalibration2();

        // Act
        var connecting = ConnectAsync(cancel.Token);
        if (reason is "cancel" or "detach" or "lost")
        {
            await _second.Task.WaitAsync(Timeout);
            if (reason == "cancel") cancel.Cancel();
            else if (reason == "detach") Emit([5, 0, 4, 0x36, 0]);
            else _lost?.Invoke(_ble.Object);
        }
        var result = await connecting.WaitAsync(Timeout);

        // Assert
        result.Should().Be(reason == "cancel" ? DeviceConnectionResult.Canceled : DeviceConnectionResult.Error);
        _writes.Should().NotContain(f => f.Length == 13 && f[11] == 4);
        if (reason == "wrong type") _writes.Should().NotContain(f => f[3] == PORT_PLAYVM);
        if (reason == "lost") _cleanup.Should().Equal("disable", "release");
    }

    [Fact]
    public async Task DisconnectAsync_FailedNeutral_AttemptsRemainingStepsInOrder()
    {
        // Arrange
        _throwOnNeutral = true;
        (await ConnectAsync()).Should().Be(DeviceConnectionResult.Ok);

        // Act
        await _device.DisconnectAsync();

        // Assert
        _cleanup.Should().Equal(Convert.ToHexString(BuildPlayVmDrive()),
            Convert.ToHexString(BuildPortOutput_DirectMode(PORT_HUB_LED, HUB_LED_MODE_COLOR, HUB_LED_COLOR_WHITE)),
            "04000202", "disable", "release");
    }

    [Fact]
    public async Task ResetOutputAsync_HeldInputs_RecalibratesWithoutRestartOrDirectSteering()
    {
        // Arrange
        (await ConnectAsync(steering: true)).Should().Be(DeviceConnectionResult.Ok);
        await UntilAsync(() => _writes.Any(f => f.SequenceEqual(BuildPlayVmDrive())));

        // Act
        _device.SetOutput(TechnicMoveDevice.CHANNEL_VM, -0.5f);
        _device.SetOutput(2, 0.5f);
        _device.SetOutput(0, 0.3f);
        _device.SetOutput(1, -0.3f);
        _device.SetOutput(3, -1f);
        await UntilAsync(() => _writes.Count(f => f.SequenceEqual(BuildPlayVmDrive(-50, 30))) >= 2);
        await _device.ResetOutputAsync(2, 0.8f, CancellationToken.None);
        await _device.DisconnectAsync();

        // Assert
        _writes.Count(f => f.SequenceEqual(BuildPlayVmStart())).Should().Be(1);
        _writes.Count(f => f.SequenceEqual(BuildPlayVmCalibration1())).Should().Be(2);
        _writes.Count(f => f.SequenceEqual(BuildPlayVmCalibration2())).Should().Be(2);
        _writes.Should().NotContain(f => f[3] == PORT_STEERING_MOTOR);
        _writes.Should().Contain(f => f[3] == PORT_DRIVE_MOTOR_1 && f[7] == 30);
        _writes.Should().Contain(f => f[3] == PORT_DRIVE_MOTOR_2 && f[7] == 226);
        _writes.Should().Contain(f => f[3] == PORT_6LEDS && f[8] == 100);
    }

    [Fact]
    public async Task ConnectAsync_FreshExecutingWithoutRunning_SteersInBothDirections()
    {
        // Arrange
        _complete = false;
        var connecting = ConnectAsync(steering: true);
        await _second.Task.WaitAsync(Timeout);

        // Act
        Emit(Executing);
        var result = await connecting.WaitAsync(Timeout);
        _device.SetOutput(2, -1f);
        await UntilAsync(() => _writes.Any(f => f.SequenceEqual(BuildPlayVmDrive(0, -60))));
        _device.SetOutput(2, 1f);
        await UntilAsync(() => _writes.Any(f => f.SequenceEqual(BuildPlayVmDrive(0, 60))));
        await _device.DisconnectAsync();

        // Assert
        result.Should().Be(DeviceConnectionResult.Ok);
        _writes.Count(f => f.SequenceEqual(BuildPlayVmStart())).Should().Be(1);
        _writes.Should().NotContain(f => f[3] == PORT_STEERING_MOTOR);
    }

    [Fact]
    public async Task ConnectAsync_Reconnect_IgnoresOldCallbacks()
    {
        // Arrange
        (await ConnectAsync()).Should().Be(DeviceConnectionResult.Ok);
        var previous = _notify;
        var lost = _lost;
        await _device.DisconnectAsync();
        _complete = false;
        _writes.Clear();

        // Act
        var connecting = ConnectAsync();
        await UntilAsync(() => _writes.Any(f => f.SequenceEqual(BuildPlayVmCalibration2())));
        previous?.Invoke(CharacteristicUuid, Executing);
        previous?.Invoke(CharacteristicUuid, Running);
        lost?.Invoke(_ble.Object);
        await Task.Delay(100);
        connecting.IsCompleted.Should().BeFalse();
        Emit(Executing);
        Emit(Running);
        var result = await connecting.WaitAsync(Timeout);
        await _device.DisconnectAsync();

        // Assert
        result.Should().Be(DeviceConnectionResult.Ok);
    }

    [Fact]
    public async Task SetOutput_StandardMode_InitializesAllPhysicalChannelsAndIgnoresVm()
    {
        // Arrange
        var result = await _device.ConnectAsync(false, _ => { }, [], true, false, CancellationToken.None);
        result.Should().Be(DeviceConnectionResult.Ok);
        await UntilAsync(() => _writes.Any(f => f[3] == PORT_STEERING_MOTOR));

        // Act
        _device.SetOutput(TechnicMoveDevice.CHANNEL_VM, 1);
        _device.SetOutput(0, -0.5f);
        _device.SetOutput(8, -1);
        await UntilAsync(() => _writes.Any(f => f[3] == PORT_DRIVE_MOTOR_1 && f[7] == 206) &&
            _writes.Any(f => f[3] == PORT_6LEDS && f[7] == 32 && f[8] == 100));
        await _device.DisconnectAsync();

        // Assert
        _writes.Should().Contain(f => f[3] == PORT_DRIVE_MOTOR_2 && f[7] == 0);
        _writes.Should().NotContain(f => f[3] == PORT_PLAYVM);
    }

    [Fact]
    public async Task ConnectAsync_DeviceTest_UsesStandardMode()
    {
        // Arrange
        _attachment = null;

        // Act
        var result = await ConnectAsync(start: false);
        _device.SetOutput(TechnicMoveDevice.CHANNEL_VM, 1);
        await _device.DisconnectAsync();

        // Assert
        result.Should().Be(DeviceConnectionResult.Ok);
        _writes.Should().NotContain(f => f[3] == PORT_PLAYVM);
        _cleanup.Should().Equal("disable", "release");
    }
}

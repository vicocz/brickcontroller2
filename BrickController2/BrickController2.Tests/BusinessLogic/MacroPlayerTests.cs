using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BrickController2.BusinessLogic;
using BrickController2.CreationManagement;
using BrickController2.DeviceManagement;
using BrickController2.DeviceManagement.Macros;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BrickController2.Tests.BusinessLogic;

public class MacroPlayerTests
{
    private readonly MacroPlayer _player = new(NullLogger<MacroPlayer>.Instance);

    [Fact]
    public async Task Invoke_OneShotMacro_ExecutesMacro()
    {
        // Arrange
        var device = CreateDevice("dev-1", MacroKind.OneShot, out _);

        // Act
        _player.Invoke(device.Object, CreateAction());
        await _player.StopAsync();

        // Assert
        device.Verify(d => d.ExecuteMacroAsync(It.Is<MacroInvocation>(i => i.DescriptorId == "m" && i.IsActive == null), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Invoke_UnknownMacro_DoesNothing()
    {
        // Arrange
        var device = CreateDevice("dev-1", MacroKind.OneShot, out _);
        var action = CreateAction();
        action.MacroId = "unknown";

        // Act
        _player.Invoke(device.Object, action);
        await _player.StopAsync();

        // Assert
        device.Verify(d => d.ExecuteMacroAsync(It.IsAny<MacroInvocation>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_ToggleMacroTwice_ExecutesOnThenOff()
    {
        // Arrange
        var device = CreateDevice("dev-1", MacroKind.Toggle, out var calls);

        // Act
        _player.Invoke(device.Object, CreateAction());
        _player.Invoke(device.Object, CreateAction());
        await _player.StopAsync();

        // Assert
        calls.Should().Equal(true, false);
    }

    [Fact]
    public async Task SetActive_SameStateTwice_ExecutesOnce()
    {
        // Arrange
        var device = CreateDevice("dev-1", MacroKind.Toggle, out var calls);

        // Act
        _player.SetActive(device.Object, CreateAction(), true);
        _player.SetActive(device.Object, CreateAction(), true);
        await _player.StopAsync();

        // Assert - on, then off by stop
        calls.Should().Equal(true, false);
    }

    [Fact]
    public async Task StopAsync_ActiveToggle_SwitchesOff()
    {
        // Arrange
        var device = CreateDevice("dev-1", MacroKind.Toggle, out var calls);
        _player.Invoke(device.Object, CreateAction());

        // Act
        await _player.StopAsync();
        await _player.StopAsync();

        // Assert
        calls.Should().Equal(true, false);
    }

    [Fact]
    public async Task Invoke_SlowMacroOnSameDevice_KeepsOrder()
    {
        // Arrange
        var order = new List<bool>();
        var gate = new TaskCompletionSource();
        var device = new Mock<Device>("dev", "00:00:00:00:00:00", Mock.Of<IDeviceRepository>());
        device.SetupGet(d => d.AvailableMacros).Returns([new MacroDescriptor("m", "k", MacroScope.Device, MacroKind.Toggle)]);
        device.Setup(d => d.ExecuteMacroAsync(It.IsAny<MacroInvocation>(), It.IsAny<CancellationToken>()))
            .Returns<MacroInvocation, CancellationToken>(async (i, _) =>
            {
                if (i.IsActive == true)
                {
                    await gate.Task;
                }
                order.Add(i.IsActive == true);
                return true;
            });

        // Act
        _player.Invoke(device.Object, CreateAction());
        _player.Invoke(device.Object, CreateAction());
        gate.SetResult();
        await _player.StopAsync();

        // Assert
        order.Should().Equal(true, false);
    }

    [Fact]
    public async Task StopAsync_FailedOff_RetriesOnNextStop()
    {
        // Arrange
        var calls = new List<bool>();
        var device = CreateDevice("dev-1", MacroKind.Toggle, calls, i => i.IsActive == true || calls.Count > 2);
        _player.SetActive(device.Object, CreateAction(), true);

        // Act
        await _player.StopAsync();
        await _player.StopAsync();
        await _player.StopAsync();

        // Assert - on, failed off, successful off, nothing left to stop
        calls.Should().Equal(true, false, false);
    }

    [Fact]
    public async Task SetActive_FailedOn_AllowsRetry()
    {
        // Arrange
        var calls = new List<bool>();
        var device = CreateDevice("dev-1", MacroKind.Toggle, calls, _ => calls.Count > 1);

        // Act
        _player.SetActive(device.Object, CreateAction(), true);
        await _player.StopAsync();
        _player.SetActive(device.Object, CreateAction(), true);
        await _player.StopAsync();

        // Assert - failed on (not tracked, so no off), retried on, off by stop
        calls.Should().Equal(true, true, false);
    }

    [Fact]
    public async Task SetActive_ThrowingOn_AllowsRetry()
    {
        // Arrange
        var calls = new List<bool>();
        var device = CreateDevice("dev-1", MacroKind.Toggle, calls, _ => calls.Count > 1 ? true : throw new System.InvalidOperationException());

        // Act
        _player.SetActive(device.Object, CreateAction(), true);
        await _player.StopAsync();
        _player.SetActive(device.Object, CreateAction(), true);
        await _player.StopAsync();

        // Assert
        calls.Should().Equal(true, true, false);
    }

    [Fact]
    public async Task SetActive_FailedOnWithOffQueued_SkipsOff()
    {
        // Arrange
        var order = new List<bool>();
        var gate = new TaskCompletionSource();
        var device = new Mock<Device>("dev", "00:00:00:00:00:00", Mock.Of<IDeviceRepository>());
        device.SetupGet(d => d.AvailableMacros).Returns([new MacroDescriptor("m", "k", MacroScope.Device, MacroKind.Toggle)]);
        device.Setup(d => d.ExecuteMacroAsync(It.IsAny<MacroInvocation>(), It.IsAny<CancellationToken>()))
            .Returns<MacroInvocation, CancellationToken>(async (i, _) =>
            {
                if (i.IsActive == true)
                {
                    await gate.Task;
                    order.Add(true);
                    return false;
                }
                order.Add(false);
                return true;
            });

        // Act
        _player.SetActive(device.Object, CreateAction(), true);
        _player.SetActive(device.Object, CreateAction(), false);
        gate.SetResult();
        await _player.StopAsync();
        await _player.StopAsync();

        // Assert - ON failed, so the device was never on and the queued OFF is skipped
        order.Should().Equal(true);
    }

    [Fact]
    public async Task SetActive_FailedOffThenOn_KeepsRunningEffectTrackedForStop()
    {
        // Arrange
        var toggleCalls = new List<bool>();
        var offGate = new TaskCompletionSource();
        var drained = new TaskCompletionSource();
        var device = new Mock<Device>("dev", "00:00:00:00:00:00", Mock.Of<IDeviceRepository>());
        device.SetupGet(d => d.AvailableMacros).Returns(
        [
            new MacroDescriptor("m", "k", MacroScope.Device, MacroKind.Toggle),
            new MacroDescriptor("o", "k", MacroScope.Device, MacroKind.OneShot),
        ]);
        device.Setup(d => d.ExecuteMacroAsync(It.IsAny<MacroInvocation>(), It.IsAny<CancellationToken>()))
            .Returns<MacroInvocation, CancellationToken>(async (i, _) =>
            {
                if (i.DescriptorId == "o")
                {
                    drained.SetResult();
                    return true;
                }

                toggleCalls.Add(i.IsActive == true);
                var call = toggleCalls.Count;
                if (call == 2)
                {
                    await offGate.Task;
                }
                // 1: ON ok, 2: OFF fails, 3: OFF by stop ok
                return call != 2;
            });
        var oneShot = CreateAction();
        oneShot.MacroId = "o";

        // Act
        _player.SetActive(device.Object, CreateAction(), true);
        _player.SetActive(device.Object, CreateAction(), false);
        _player.SetActive(device.Object, CreateAction(), true);
        offGate.SetResult();
        _player.Invoke(device.Object, oneShot);
        await drained.Task;
        await _player.StopAsync();

        // Assert - OFF failed, so the effect is still on: the ON request is skipped and stop sends OFF
        toggleCalls.Should().Equal(true, false, false);
    }

    [Fact]
    public async Task Start_AfterStopWithSlowPendingMacro_SwitchesOffConfirmedToggle()
    {
        // Arrange
        var toggleCalls = new List<bool>();
        var gate = new TaskCompletionSource();
        var device = new Mock<Device>("dev", "00:00:00:00:00:00", Mock.Of<IDeviceRepository>());
        device.SetupGet(d => d.AvailableMacros).Returns(
        [
            new MacroDescriptor("m", "k", MacroScope.Device, MacroKind.Toggle),
            new MacroDescriptor("o", "k", MacroScope.Device, MacroKind.OneShot),
        ]);
        device.Setup(d => d.ExecuteMacroAsync(It.IsAny<MacroInvocation>(), It.IsAny<CancellationToken>()))
            .Returns<MacroInvocation, CancellationToken>(async (i, _) =>
            {
                if (i.DescriptorId == "o")
                {
                    await gate.Task;
                    return true;
                }

                toggleCalls.Add(i.IsActive == true);
                return true;
            });
        var oneShot = CreateAction();
        oneShot.MacroId = "o";
        _player.SetActive(device.Object, CreateAction(), true);
        _player.Invoke(device.Object, oneShot);

        // Act
        var stopping = _player.StopAsync();
        _player.Start();
        gate.SetResult();
        await stopping;
        await _player.StopAsync();

        // Assert - OFF cleanup from the previous session still runs after the new session started
        toggleCalls.Should().Equal(true, false);
    }

    private static ControllerAction CreateAction() => new()
    {
        MacroId = "m",
        Channel = ControllerAction.NoChannel,
        ButtonType = ControllerButtonType.Macro,
    };

    private static Mock<Device> CreateDevice(string name, MacroKind kind, out List<bool> calls)
    {
        var recorded = new List<bool>();
        calls = recorded;
        var device = new Mock<Device>(name, "00:00:00:00:00:00", Mock.Of<IDeviceRepository>());
        device.SetupGet(d => d.AvailableMacros).Returns([new MacroDescriptor("m", "k", MacroScope.Device, kind)]);
        device.Setup(d => d.ExecuteMacroAsync(It.IsAny<MacroInvocation>(), It.IsAny<CancellationToken>()))
            .Returns<MacroInvocation, CancellationToken>((i, _) =>
            {
                recorded.Add(i.IsActive ?? false);
                return Task.FromResult(true);
            });
        return device;
    }

    private static Mock<Device> CreateDevice(string name, MacroKind kind, List<bool> calls, System.Func<MacroInvocation, bool> result)
    {
        var device = new Mock<Device>(name, "00:00:00:00:00:00", Mock.Of<IDeviceRepository>());
        device.SetupGet(d => d.AvailableMacros).Returns([new MacroDescriptor("m", "k", MacroScope.Device, kind)]);
        device.Setup(d => d.ExecuteMacroAsync(It.IsAny<MacroInvocation>(), It.IsAny<CancellationToken>()))
            .Returns<MacroInvocation, CancellationToken>((i, _) =>
            {
                calls.Add(i.IsActive ?? false);
                return Task.FromResult(result(i));
            });
        return device;
    }
}

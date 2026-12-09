using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BrickController2.BusinessLogic;
using BrickController2.CreationManagement;
using BrickController2.DeviceManagement;
using BrickController2.DeviceManagement.Macros;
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
        Assert.Equal([true, false], calls);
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
        Assert.Equal([true, false], calls);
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
        Assert.Equal([true, false], calls);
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
        Assert.Equal([true, false], order);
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
}

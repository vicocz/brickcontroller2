using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BrickController2.CreationManagement;
using BrickController2.DeviceManagement;
using BrickController2.DeviceManagement.Macros;
using Microsoft.Extensions.Logging;

namespace BrickController2.BusinessLogic;

internal sealed class MacroPlayer(ILogger<MacroPlayer> logger) : IMacroPlayer
{
    private readonly ILogger _logger = logger;
    private readonly Lock _lock = new();
    private readonly Dictionary<(string DeviceId, string MacroId, int? Channel, MacroChoiceValue Choice), (Device Device, MacroInvocation Invocation)> _active = [];
    private readonly Dictionary<string, Task> _queues = [];

    public void Start()
    {
        lock (_lock)
        {
            _active.Clear();
        }
    }

    public Task StopAsync()
    {
        Task[] pending;
        lock (_lock)
        {
            foreach (var (device, invocation) in _active.Values.ToArray())
            {
                Enqueue(device, invocation with { IsActive = false });
            }
            _active.Clear();
            pending = [.. _queues.Values];
        }

        return Task.WhenAll(pending);
    }

    public void Invoke(Device device, ControllerAction action)
    {
        if (!TryCreateInvocation(device, action, out var macro, out var invocation))
        {
            LogMacroNotFound(device, action);
            return;
        }

        lock (_lock)
        {
            if (macro.Kind == MacroKind.Toggle)
            {
                SetActiveCore(device, invocation, !_active.ContainsKey(GetKey(device, invocation)));
            }
            else
            {
                Enqueue(device, invocation);
            }
        }
    }

    public void SetActive(Device device, ControllerAction action, bool active)
    {
        if (!TryCreateInvocation(device, action, out var macro, out var invocation))
        {
            LogMacroNotFound(device, action);
            return;
        }

        lock (_lock)
        {
            if (macro.Kind == MacroKind.Toggle)
            {
                SetActiveCore(device, invocation, active);
            }
            else if (active)
            {
                Enqueue(device, invocation);
            }
        }
    }

    private void LogMacroNotFound(Device device, ControllerAction action)
        => _logger.LogWarning("Macro [{macroId}] with scope [{scope}] not found on device [{deviceId}].",
            action.MacroId, action.MacroScope, device.Id);

    private static bool TryCreateInvocation(Device device,
        ControllerAction action,
        [NotNullWhen(true)] out MacroDescriptor? macro,
        out MacroInvocation invocation)
    {
        var found = device.AvailableMacros.FirstOrDefault(m => m.Id == action.MacroId && m.Scope == action.MacroScope);
        if (found is null)
        {
            macro = null!;
            invocation = default;
            return false;
        }

        macro = found;
        int? channel = found.Scope == MacroScope.Channel ? action.Channel : null;
        invocation = new MacroInvocation(found.Id, action.MacroChoice, channel);
        return true;
    }

    private static (string, string, int?, MacroChoiceValue) GetKey(Device device, MacroInvocation invocation)
        => (device.Id, invocation.DescriptorId, invocation.Channel, invocation.ChoiceValue);

    private void SetActiveCore(Device device, MacroInvocation invocation, bool active)
    {
        var key = GetKey(device, invocation);
        if (_active.ContainsKey(key) == active)
        {
            return;
        }

        invocation = invocation with { IsActive = active };
        if (active)
        {
            _active[key] = (device, invocation);
        }
        else
        {
            _active.Remove(key);
        }

        Enqueue(device, invocation);
    }

    // one queue per device: calls to the same device are serialized, different devices do not block each other
    private void Enqueue(Device device, MacroInvocation invocation)
    {
        _queues.TryGetValue(device.Id, out var tail);

        // idle queue: start right away (runs synchronously until the first await)
        _queues[device.Id] = tail is null || tail.IsCompleted
            ? ExecuteSafelyAsync(device, invocation)
            : tail.ContinueWith(_ => ExecuteSafelyAsync(device, invocation), TaskScheduler.Default).Unwrap();
    }

    private async Task ExecuteSafelyAsync(Device device, MacroInvocation invocation)
    {
        try
        {
            _logger.LogDebug("Executing macro [{macroId}] on device [{deviceId}] [Channel:{channel}, Choice:{choice}, IsActive:{isActive}].",
                invocation.DescriptorId, device.Id, invocation.Channel, invocation.ChoiceValue, invocation.IsActive);
            await device.ExecuteMacroAsync(invocation, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // fire-and-forget: swallow macro execution errors
            _logger.LogError(ex, "Failed to execute macro [{macroId}] on device [{deviceId}].",
                invocation.DescriptorId, device.Id);
        }
    }
}

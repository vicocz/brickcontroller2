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
    // toggles the device has confirmed as ON; decisions are taken when a job runs on the device queue
    private readonly Dictionary<(string DeviceId, string MacroId, int? Channel, MacroChoiceValue Choice), MacroInvocation> _confirmed = [];
    private readonly Dictionary<string, (Device Device, Task Tail)> _queues = [];

    public void Start()
    {
        lock (_lock)
        {
            // retry cleanup per device on its queue: toggles whose OFF failed during a previous StopAsync
            // are retained in _confirmed until switching them off succeeds
            foreach (var (device, _) in _queues.Values.ToArray())
            {
                Enqueue(device, () => SwitchOffAllAsync(device));
            }
        }
    }

    public Task StopAsync()
    {
        Task[] pending;
        lock (_lock)
        {
            foreach (var (device, _) in _queues.Values.ToArray())
            {
                Enqueue(device, () => SwitchOffAllAsync(device));
            }
            pending = [.. _queues.Values.Select(q => q.Tail)];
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
                Enqueue(device, () => SetStateAsync(device, invocation, null));
            }
            else
            {
                Enqueue(device, () => ExecuteSafelyAsync(device, invocation));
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
                Enqueue(device, () => SetStateAsync(device, invocation, active));
            }
            else if (active)
            {
                Enqueue(device, () => ExecuteSafelyAsync(device, invocation));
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
            macro = null;
            invocation = default;
            return false;
        }

        macro = found;
        int? channel = found.Scope == MacroScope.Channel ? action.Channel : null;
        invocation = new MacroInvocation(found.Id, NormalizeChoice(found, action.MacroChoice), channel);
        return true;

        static MacroChoiceValue NormalizeChoice(MacroDescriptor macro, MacroChoiceValue value)
        {
            foreach (var choice in macro.Choices)
            {
                if (choice.Value.ValueEquals(value))
                {
                    return choice.Value;
                }
            }
            return value;
        }
    }

    private static (string, string, int?, MacroChoiceValue) GetKey(Device device, MacroInvocation invocation)
        => (device.Id, invocation.DescriptorId, invocation.Channel, invocation.ChoiceValue);

    // runs on the device queue; active == null flips the confirmed state
    private async Task SetStateAsync(Device device, MacroInvocation invocation, bool? active)
    {
        var key = GetKey(device, invocation);
        bool isActive;
        lock (_lock)
        {
            isActive = _confirmed.ContainsKey(key);
        }

        var target = active ?? !isActive;
        if (target == isActive)
        {
            return;
        }

        invocation = invocation with { IsActive = target };
        if (!await ExecuteSafelyAsync(device, invocation))
        {
            return;
        }

        lock (_lock)
        {
            if (target)
            {
                _confirmed[key] = invocation;
            }
            else
            {
                _confirmed.Remove(key);
            }
        }
    }

    private async Task SwitchOffAllAsync(Device device)
    {
        MacroInvocation[] active;
        lock (_lock)
        {
            active = [.. _confirmed.Where(e => e.Key.DeviceId == device.Id).Select(e => e.Value)];
        }

        foreach (var invocation in active)
        {
            await SetStateAsync(device, invocation, false);
        }
    }

    // one queue per device: calls to the same device are serialized, different devices do not block each other
    private void Enqueue(Device device, Func<Task> job)
    {
        _queues.TryGetValue(device.Id, out var queue);

        // idle queue: start right away (runs synchronously until the first await)
        var tail = queue.Tail is null || queue.Tail.IsCompleted
            ? job()
            : queue.Tail.ContinueWith(_ => job(), TaskScheduler.Default).Unwrap();
        _queues[device.Id] = (device, tail);
    }

    private async Task<bool> ExecuteSafelyAsync(Device device, MacroInvocation invocation)
    {
        try
        {
            _logger.LogDebug("Executing macro [{macroId}] on device [{deviceId}] [Channel:{channel}, Choice:{choice}, IsActive:{isActive}].",
                invocation.DescriptorId, device.Id, invocation.Channel, invocation.ChoiceValue, invocation.IsActive);
            if (await device.ExecuteMacroAsync(invocation, CancellationToken.None))
            {
                return true;
            }

            _logger.LogWarning("Macro [{macroId}] on device [{deviceId}] was not executed.",
                invocation.DescriptorId, device.Id);
        }
        catch (Exception ex)
        {
            // fire-and-forget: swallow macro execution errors
            _logger.LogError(ex, "Failed to execute macro [{macroId}] on device [{deviceId}].", invocation.DescriptorId, device.Id);
        }

        return false;
    }
}

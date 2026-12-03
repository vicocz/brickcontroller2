using System;
using System.Threading;

namespace BrickController2.DeviceManagement.Lego;

/// <summary>
/// Thread-safe tracking of stepper channels: converts input values into requested steps
/// and keeps track of steps already applied to the device.
/// </summary>
internal class StepperOutputs
{
    private static readonly Half FullValue = (Half)100;

    private readonly int[] _appliedSteps;
    private readonly int[] _requestedSteps;
    private readonly Half[] _lastValues;
    private readonly Lock _lock = new();

    public StepperOutputs(int channelCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(channelCount);

        _appliedSteps = new int[channelCount];
        _requestedSteps = new int[channelCount];
        _lastValues = new Half[channelCount];
    }

    public int ChannelCount => _appliedSteps.Length;

    /// <summary>
    /// Stores input value; a step is requested only on transition to full (positive or negative) value.
    /// </summary>
    public void SetInput(int channel, Half value)
    {
        lock (_lock)
        {
            if (value != _lastValues[channel] && Half.Abs(value) == FullValue)
            {
                _requestedSteps[channel] += value > Half.Zero ? 1 : -1;
            }
            _lastValues[channel] = value;
        }
    }

    /// <summary>
    /// Returns <c>true</c> if requested steps differ from applied steps.
    /// </summary>
    public bool TryGetPendingSteps(int channel, out int steps)
    {
        lock (_lock)
        {
            steps = _requestedSteps[channel];
            return steps != _appliedSteps[channel];
        }
    }

    /// <summary>
    /// Marks given number of steps as applied to the device.
    /// </summary>
    public void Commit(int channel, int steps)
    {
        lock (_lock)
        {
            _appliedSteps[channel] = steps;
        }
    }

    public void Reset(int channel)
    {
        lock (_lock)
        {
            _appliedSteps[channel] = 0;
            _requestedSteps[channel] = 0;
            _lastValues[channel] = Half.Zero;
        }
    }

    public void ResetAll()
    {
        lock (_lock)
        {
            _appliedSteps.AsSpan().Clear();
            _requestedSteps.AsSpan().Clear();
            _lastValues.AsSpan().Clear();
        }
    }
}

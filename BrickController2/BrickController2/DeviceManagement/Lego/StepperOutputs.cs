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
    private readonly bool[] _latched;
    private readonly Lock _lock = new();

    public StepperOutputs(int channelCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(channelCount);

        _appliedSteps = new int[channelCount];
        _requestedSteps = new int[channelCount];
        _latched = new bool[channelCount];
    }

    public int ChannelCount => _appliedSteps.Length;

    /// <summary>
    /// Stores input value; a step is requested on reaching full (positive or negative) value,
    /// next step requires the input to return to neutral first.
    /// </summary>
    public void SetInput(int channel, Half value)
    {
        lock (_lock)
        {
            if (value == Half.Zero)
            {
                _latched[channel] = false;
            }
            else if (!_latched[channel] && Half.Abs(value) == FullValue)
            {
                _requestedSteps[channel] += value > Half.Zero ? 1 : -1;
                _latched[channel] = true;
            }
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
            _latched[channel] = false;
        }
    }

    public void ResetAll()
    {
        lock (_lock)
        {
            _appliedSteps.AsSpan().Clear();
            _requestedSteps.AsSpan().Clear();
            _latched.AsSpan().Clear();
        }
    }
}

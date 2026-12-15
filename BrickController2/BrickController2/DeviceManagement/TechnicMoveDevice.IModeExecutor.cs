using System;
using System.Threading;
using System.Threading.Tasks;

namespace BrickController2.DeviceManagement;

internal partial class TechnicMoveDevice
{
    /// <summary>
    /// Result of mode specific output processing.
    /// </summary>
    /// <param name="Abort">The whole output batch should be abandoned (failure).</param>
    /// <param name="Success">Mode specific outputs were processed without errors.</param>
    /// <param name="Sent">Mode specific outputs were actually sent.</param>
    private readonly record struct ModeOutputs(bool Abort, bool Success, bool Sent);

    /// <summary>
    /// Encapsulates behavior and state which differs between PLAYVM and standard mode.
    /// An instance lives for a single connection.
    /// </summary>
    private interface IModeExecutor
    {
        byte HubLedColor { get; }

        /// <summary>Mode specific initialization right after peripherals attached.</summary>
        Task<bool> InitializeAsync(CancellationToken token);

        /// <summary>Mode specific port configuration, executed after common setup.</summary>
        Task<bool> ConfigurePortsAsync(CancellationToken token);

        /// <summary>Best effort cleanup before notifications are disabled.</summary>
        ValueTask CleanupAsync(CancellationToken token);

        void ResetSession();

        void ResetOutputValues();

        /// <summary>Returns true when the value was consumed by the mode.</summary>
        bool TrySetOutput(int channel, Half value);

        Task ResetOutputAsync(int channel, int baseAngle, CancellationToken token);

        ValueTask<ModeOutputs> SendModeOutputsAsync(CancellationToken token);

        /// <summary>Sends a value for A, B or C channel.</summary>
        ValueTask<bool> SendChannelOutputAsync(int channel, Half value, CancellationToken token);

        bool TryProcessMessageData(byte messageType, ReadOnlySpan<byte> data);
    }
}

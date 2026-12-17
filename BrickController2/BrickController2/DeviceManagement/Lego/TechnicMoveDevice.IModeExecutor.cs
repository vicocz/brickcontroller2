using System;
using System.Threading;
using System.Threading.Tasks;

namespace BrickController2.DeviceManagement.Lego;

internal partial class TechnicMoveDevice
{
    private readonly record struct ModeOutputs(bool Success, bool Sent);

    private interface IModeExecutor
    {
        void SetOutput(int channel, Half value);
        void ResetValues();
        Task<bool> SetupAsync(CancellationToken token);
        Task ResetAsync(int channel, float value, CancellationToken token);
        ValueTask<ModeOutputs> SendAsync(CancellationToken token);
        ValueTask<bool> SendMotorAsync(int channel, Half value, CancellationToken token);
        void Observe(ReadOnlySpan<byte> data);
        ValueTask CleanupAsync(CancellationToken token);
    }
}

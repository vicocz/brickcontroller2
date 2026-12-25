using Microsoft.Extensions.Logging;
using System;

namespace BrickController2.Helpers
{
    /// <summary>
    /// Receiver of the messages written through <see cref="Log"/>.
    /// Sinks are registered with <see cref="Log.AddSink"/> and work in every build configuration,
    /// so diagnostics tools can collect log output in Release builds as well.
    /// Log calls work on a snapshot of the registered sinks: a call that is already in flight
    /// may still invoke a sink briefly after its registration was disposed.
    /// </summary>
    public interface ILogSink
    {
        /// <summary>
        /// Called for every message written through <see cref="Log"/>.
        /// Implementations must be fast, thread-safe and must not throw.
        /// </summary>
        /// <param name="level">Severity of the message.</param>
        /// <param name="message">The message text.</param>
        /// <param name="exception">Optional exception belonging to the message.</param>
        void Write(LogLevel level, string message, Exception? exception);
    }
}

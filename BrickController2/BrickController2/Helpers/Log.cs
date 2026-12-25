using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;

namespace BrickController2.Helpers
{
    /// <summary>
    /// Minimal static logging facade.
    /// In DEBUG builds every message is also written to the debugger output.
    /// In all builds the messages are forwarded to the registered <see cref="ILogSink"/> instances.
    /// </summary>
    public static class Log
    {
        // Copy-on-write list: writers never lock, registering/removing a sink is rare.
        private static ImmutableArray<ILogSink> _sinks = ImmutableArray<ILogSink>.Empty;

        /// <summary>
        /// Registers a sink that receives all following messages.
        /// </summary>
        /// <param name="sink">The sink to register.</param>
        /// <returns>
        /// A handle that removes the sink again when disposed.
        /// A log call that is already in flight works on a snapshot of the sink list,
        /// so it may still invoke the sink briefly after the handle was disposed.
        /// </returns>
        public static IDisposable AddSink(ILogSink sink)
        {
            ArgumentNullException.ThrowIfNull(sink);

            ImmutableInterlocked.Update(ref _sinks, sinks => sinks.Add(sink));
            return new SinkRegistration(sink);
        }

        /// <summary>
        /// Writes a debug message.
        /// </summary>
        /// <param name="message">The message text.</param>
        public static void Debug(string message)
        {
#if DEBUG
            System.Diagnostics.Debug.WriteLine(message);
#endif
            Forward(LogLevel.Debug, message, null);
        }

        /// <summary>
        /// Writes an error message with an optional exception.
        /// </summary>
        /// <param name="message">The message text.</param>
        /// <param name="ex">Optional exception belonging to the message.</param>
        public static void Error(string message, Exception? ex = null)
        {
#if DEBUG
            System.Diagnostics.Debug.WriteLine(message);
            if (ex is not null)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
#endif
            Forward(LogLevel.Error, message, ex);
        }

        /// <summary>
        /// Hands a message to all registered sinks; a failing sink never disturbs the caller or other sinks.
        /// </summary>
        private static void Forward(LogLevel level, string message, Exception? ex)
        {
            foreach (var sink in _sinks)
            {
                try
                {
                    sink.Write(level, message, ex);
                }
                catch
                {
                    // Logging must never break the application.
                }
            }
        }

        /// <summary>
        /// Handle returned by <see cref="AddSink"/>; removes the sink on dispose.
        /// </summary>
        private sealed class SinkRegistration(ILogSink sink) : IDisposable
        {
            private int _disposed;

            public void Dispose()
            {
                // Only the first Dispose call removes the sink; the reference comparer removes exactly
                // this instance (not an Equals-equal one) and one entry per registration.
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                {
                    ImmutableInterlocked.Update(ref _sinks, sinks => sinks.Remove(sink, ReferenceEqualityComparer.Instance));
                }
            }
        }
    }
}

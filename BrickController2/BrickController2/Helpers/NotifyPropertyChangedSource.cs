using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace BrickController2.Helpers
{
    /// <summary>
    /// Base class of the observable core objects. Property change notifications are posted to a dispatcher, by default the
    /// MAUI main thread.
    /// </summary>
    public abstract class NotifyPropertyChangedSource : INotifyPropertyChanged
    {
        /// <summary>
        /// Backing field of <see cref="Dispatch"/>.
        /// </summary>
        private static Action<Action> _dispatch = Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread;

        /// <summary>
        /// Posts an action to the thread that delivers the notifications. The default is the MAUI main thread. A host
        /// without a MAUI main thread (for example a headless host or a test runner) can replace it.
        /// <para>
        /// The hook is a startup-only setting: configure it once, before any notification is raised and before worker
        /// threads that raise notifications are started. It is deliberately not synchronized, so it must not be
        /// replaced while notifications are in flight.
        /// </para>
        /// </summary>
        /// <exception cref="ArgumentNullException">The value assigned is <c>null</c>.</exception>
        public static Action<Action> Dispatch
        {
            get => _dispatch;
            set => _dispatch = value ?? throw new ArgumentNullException(nameof(value));
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void RaisePropertyChanged([CallerMemberName]string? propertyName = null)
        {
            if (PropertyChanged is null)
                return;

            Dispatch(() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName)));
        }
    }
}

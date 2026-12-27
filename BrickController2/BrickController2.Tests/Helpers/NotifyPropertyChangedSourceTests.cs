// NotifyPropertyChangedSourceTests: tests of the replaceable dispatcher of property change notifications.
using System;
using System.Collections.Generic;
using BrickController2.Helpers;
using FluentAssertions;
using Xunit;

namespace BrickController2.Tests.Helpers
{
    /// <summary>
    /// The static dispatcher is process-wide, so tests that replace it must not run in parallel with any other test.
    /// </summary>
    [CollectionDefinition(DisableParallelization = true)]
    public sealed class NotifyPropertyChangedSourceCollection;

    /// <summary>
    /// Tests of <see cref="NotifyPropertyChangedSource.Dispatch"/>. The hook is static, so the tests restore it.
    /// </summary>
    [Collection(typeof(NotifyPropertyChangedSourceCollection))]
    public class NotifyPropertyChangedSourceTests
    {
        /// <summary>
        /// Minimal observable object that exposes the protected raise method.
        /// </summary>
        private sealed class Observable : NotifyPropertyChangedSource
        {
            private int _value;

            public int Value
            {
                get => _value;
                set
                {
                    _value = value;
                    RaisePropertyChanged();
                }
            }
        }

        /// <summary>
        /// Runs a test body with a replaced dispatcher and restores the previous one afterwards.
        /// </summary>
        /// <param name="dispatch">Dispatcher to install.</param>
        /// <param name="body">Test body.</param>
        private static void WithDispatcher(Action<Action> dispatch, Action body)
        {
            var previous = NotifyPropertyChangedSource.Dispatch;
            NotifyPropertyChangedSource.Dispatch = dispatch;
            try
            {
                body();
            }
            finally
            {
                NotifyPropertyChangedSource.Dispatch = previous;
            }
        }

        [Fact]
        public void ChangeWithSubscriber_DoesNotThrow_WhenTheHostHasNoMainThread()
        {
            // a host without MAUI Essentials replaces the default (which would throw there) with its own dispatcher
            var queued = new List<Action>();
            var received = new List<string?>();

            WithDispatcher(queued.Add, () =>
            {
                var item = new Observable();
                item.PropertyChanged += (_, e) => received.Add(e.PropertyName);

                var change = () => item.Value = 1;

                change.Should().NotThrow();
                received.Should().BeEmpty("the notification is delivered by the dispatcher, not inline");
                queued.ForEach(a => a());
                received.Should().Equal(nameof(Observable.Value));
            });
        }

        [Fact]
        public void Dispatch_RejectsNull_AndKeepsTheCurrentDispatcher()
        {
            WithDispatcher(_ => { }, () =>
            {
                var previous = NotifyPropertyChangedSource.Dispatch;

                var assign = () => NotifyPropertyChangedSource.Dispatch = null!;

                assign.Should().Throw<ArgumentNullException>();
                NotifyPropertyChangedSource.Dispatch.Should().BeSameAs(previous);
            });
        }

        [Fact]
        public void ChangeWithoutSubscriber_DoesNotUseTheDispatcher()
        {
            var calls = 0;

            WithDispatcher(_ => calls++, () => new Observable().Value = 1);

            calls.Should().Be(0);
        }
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;

namespace EventAwaiterKit
{
    /// <summary>Lets you await the next event without managing the subscription yourself.</summary>
    /// <remarks>
    /// Call <c>WaitForEventAsync</c> before starting the operation that raises the event.
    /// It subscribes before returning unless the timeout is zero or the token is already canceled.
    /// <para>The task completes after cleanup. If the caller has a <see cref="SynchronizationContext"/>,
    /// cleanup runs there, so await the task instead of blocking the calling thread.</para>
    /// <para>Cleanup tries to remove the handler even if subscription fails.
    /// If cleanup fails, the task faults and the handler may remain attached.</para>
    /// </remarks>
    public static class EventAwaiter
    {
        /// <summary>Waits until the event fires or the timeout expires.</summary>
        /// <param name="addHandler">Subscribes the handler to the event.</param>
        /// <param name="removeHandler">Removes the handler if present.</param>
        /// <param name="timeout">Zero to <see cref="int.MaxValue"/> milliseconds, or <see cref="Timeout.InfiniteTimeSpan"/>.</param>
        /// <param name="cancellationToken">Cancels the wait without stopping the operation.</param>
        /// <returns><see langword="true"/> if the event fires, or <see langword="false"/> if the wait times out.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="addHandler"/> or <paramref name="removeHandler"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The timeout is outside the supported range.</exception>
        /// <exception cref="OperationCanceledException">The wait was canceled.</exception>
        /// <exception cref="AggregateException">Subscription and cleanup both failed.</exception>
        public static Task<bool> WaitForEventAsync(Action<Action> addHandler, Action<Action> removeHandler, TimeSpan timeout, CancellationToken cancellationToken = default)
            => EventWait.WaitAsync(addHandler, removeHandler, signal => () => signal(true), false, timeout, cancellationToken);

        /// <summary>Waits for the next event.</summary>
        /// <param name="addHandler">Subscribes the handler to the event.</param>
        /// <param name="removeHandler">Removes the handler if present.</param>
        /// <param name="cancellationToken">Cancels the wait without stopping the operation.</param>
        /// <returns><see langword="true"/> when the event fires.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="addHandler"/> or <paramref name="removeHandler"/> is null.</exception>
        /// <exception cref="OperationCanceledException">The wait was canceled.</exception>
        /// <exception cref="AggregateException">Subscription and cleanup both failed.</exception>
        public static Task<bool> WaitForEventAsync(Action<Action> addHandler, Action<Action> removeHandler, CancellationToken cancellationToken = default)
            => WaitForEventAsync(addHandler, removeHandler, Timeout.InfiniteTimeSpan, cancellationToken);

        /// <summary>Waits until the event fires or the timeout expires.</summary>
        /// <param name="addHandler">Subscribes the handler to the event.</param>
        /// <param name="removeHandler">Removes the handler if present.</param>
        /// <param name="timeout">Zero to <see cref="int.MaxValue"/> milliseconds, or <see cref="Timeout.InfiniteTimeSpan"/>.</param>
        /// <param name="cancellationToken">Cancels the wait without stopping the operation.</param>
        /// <returns><see langword="true"/> if the event fires, or <see langword="false"/> if the wait times out.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="addHandler"/> or <paramref name="removeHandler"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The timeout is outside the supported range.</exception>
        /// <exception cref="OperationCanceledException">The wait was canceled.</exception>
        /// <exception cref="AggregateException">Subscription and cleanup both failed.</exception>
        public static Task<bool> WaitForEventAsync(Action<EventHandler> addHandler, Action<EventHandler> removeHandler, TimeSpan timeout, CancellationToken cancellationToken = default)
            => EventWait.WaitAsync(addHandler, removeHandler, signal => (sender, args) => signal(true), false, timeout, cancellationToken);

        /// <summary>Waits for the next event.</summary>
        /// <param name="addHandler">Subscribes the handler to the event.</param>
        /// <param name="removeHandler">Removes the handler if present.</param>
        /// <param name="cancellationToken">Cancels the wait without stopping the operation.</param>
        /// <returns><see langword="true"/> when the event fires.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="addHandler"/> or <paramref name="removeHandler"/> is null.</exception>
        /// <exception cref="OperationCanceledException">The wait was canceled.</exception>
        /// <exception cref="AggregateException">Subscription and cleanup both failed.</exception>
        public static Task<bool> WaitForEventAsync(Action<EventHandler> addHandler, Action<EventHandler> removeHandler, CancellationToken cancellationToken = default)
            => WaitForEventAsync(addHandler, removeHandler, Timeout.InfiniteTimeSpan, cancellationToken);

        /// <summary>Waits for the next value from the event.</summary>
        /// <typeparam name="T">The type of value the event provides.</typeparam>
        /// <param name="addHandler">Subscribes the handler to the event.</param>
        /// <param name="removeHandler">Removes the handler if present.</param>
        /// <param name="timeout">Zero to <see cref="int.MaxValue"/> milliseconds, or <see cref="Timeout.InfiniteTimeSpan"/>.</param>
        /// <param name="cancellationToken">Cancels the wait without stopping the operation.</param>
        /// <returns>The result contains the value passed to the handler. If the wait times out, <c>Occurred</c> is false.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="addHandler"/> or <paramref name="removeHandler"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The timeout is outside the supported range.</exception>
        /// <exception cref="OperationCanceledException">The wait was canceled.</exception>
        /// <exception cref="AggregateException">Subscription and cleanup both failed.</exception>
        public static Task<EventWaitResult<T>> WaitForEventAsync<T>(
            Action<Action<T>> addHandler, Action<Action<T>> removeHandler, TimeSpan timeout, CancellationToken cancellationToken = default)
            => EventWait.WaitAsync(addHandler, removeHandler,
                signal => value => signal(new EventWaitResult<T>(value)), default(EventWaitResult<T>), timeout, cancellationToken);

        /// <summary>Waits for the next value from the event.</summary>
        /// <typeparam name="T">The type of value the event provides.</typeparam>
        /// <param name="addHandler">Subscribes the handler to the event.</param>
        /// <param name="removeHandler">Removes the handler if present.</param>
        /// <param name="cancellationToken">Cancels the wait without stopping the operation.</param>
        /// <returns>The result contains the value passed to the handler.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="addHandler"/> or <paramref name="removeHandler"/> is null.</exception>
        /// <exception cref="OperationCanceledException">The wait was canceled.</exception>
        /// <exception cref="AggregateException">Subscription and cleanup both failed.</exception>
        public static Task<EventWaitResult<T>> WaitForEventAsync<T>(
            Action<Action<T>> addHandler, Action<Action<T>> removeHandler, CancellationToken cancellationToken = default)
            => WaitForEventAsync(addHandler, removeHandler, Timeout.InfiniteTimeSpan, cancellationToken);

        /// <summary>Waits for the next event and captures its arguments.</summary>
        /// <typeparam name="TEventArgs">The type of the event arguments.</typeparam>
        /// <param name="addHandler">Subscribes the handler to the event.</param>
        /// <param name="removeHandler">Removes the handler if present.</param>
        /// <param name="timeout">Zero to <see cref="int.MaxValue"/> milliseconds, or <see cref="Timeout.InfiniteTimeSpan"/>.</param>
        /// <param name="cancellationToken">Cancels the wait without stopping the operation.</param>
        /// <returns>The result contains the event arguments. If the wait times out, <c>Occurred</c> is false.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="addHandler"/> or <paramref name="removeHandler"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The timeout is outside the supported range.</exception>
        /// <exception cref="OperationCanceledException">The wait was canceled.</exception>
        /// <exception cref="AggregateException">Subscription and cleanup both failed.</exception>
        public static Task<EventWaitResult<TEventArgs>> WaitForEventAsync<TEventArgs>(
            Action<EventHandler<TEventArgs>> addHandler, Action<EventHandler<TEventArgs>> removeHandler, TimeSpan timeout, CancellationToken cancellationToken = default)
            => EventWait.WaitAsync(addHandler, removeHandler,
                signal => (sender, args) => signal(new EventWaitResult<TEventArgs>(args)), default(EventWaitResult<TEventArgs>), timeout, cancellationToken);

        /// <summary>Waits for the next event and captures its arguments.</summary>
        /// <typeparam name="TEventArgs">The type of the event arguments.</typeparam>
        /// <param name="addHandler">Subscribes the handler to the event.</param>
        /// <param name="removeHandler">Removes the handler if present.</param>
        /// <param name="cancellationToken">Cancels the wait without stopping the operation.</param>
        /// <returns>The result contains the event arguments.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="addHandler"/> or <paramref name="removeHandler"/> is null.</exception>
        /// <exception cref="OperationCanceledException">The wait was canceled.</exception>
        /// <exception cref="AggregateException">Subscription and cleanup both failed.</exception>
        public static Task<EventWaitResult<TEventArgs>> WaitForEventAsync<TEventArgs>(
            Action<EventHandler<TEventArgs>> addHandler, Action<EventHandler<TEventArgs>> removeHandler, CancellationToken cancellationToken = default)
            => WaitForEventAsync(addHandler, removeHandler, Timeout.InfiniteTimeSpan, cancellationToken);
    }
}

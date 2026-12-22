using System.Collections.Concurrent;

namespace EventAwaiterKit.Tests;

[TestClass]
public sealed class LifecycleContractTests
{
    private static readonly TimeSpan s_testTimeout = TimeSpan.FromSeconds(5);

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(1)]
    [DataRow(3)]
    public async Task ValidationAndPreCancellationNeverSubscribe(int shape)
    {
        var calls = 0;
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var invalidTimeouts = new[]
        {
            TimeSpan.FromTicks(-1),
            TimeSpan.FromMilliseconds(-0.5),
            TimeSpan.FromMilliseconds(-2),
            TimeSpan.FromMilliseconds(int.MaxValue).Add(TimeSpan.FromTicks(1)),
            TimeSpan.MaxValue
        };

        foreach (var timeout in invalidTimeouts)
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => WaitAsync(shape, _ => calls++, _ => calls++, timeout, cts.Token));
        }

        var canceled = WaitAsync(shape, _ => calls++, _ => calls++, TimeSpan.Zero, cts.Token);
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => canceled);
        Assert.AreEqual(cts.Token, error.CancellationToken);
        Assert.IsTrue(canceled.IsCanceled);

        Assert.IsFalse(await WaitAsync(shape, _ => calls++, _ => calls++, TimeSpan.Zero));

        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(1)]
    [DataRow(3)]
    public async Task SubscriptionAndCleanupUseSameHandlerExactlyOnce(int shape)
    {
        Action? attached = null;
        var removes = 0;

        var wait = WaitAsync(shape, h => attached = h, h =>
        {
            Assert.AreSame(attached, h);

            attached = null;
            removes++;
        }, TimeSpan.FromMilliseconds(int.MaxValue));

        Assert.IsNotNull(attached);
        var lateCallback = attached;

        lateCallback();
        Assert.IsTrue(await wait.WaitAsync(s_testTimeout));

        lateCallback();
        Assert.IsNull(attached);
        Assert.AreEqual(1, removes);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(1)]
    [DataRow(3)]
    public async Task CancellationDuringSubscriptionWaitsForAccessorExit(int shape)
    {
        using var cts = new CancellationTokenSource();
        var insideAdd = false;
        var removes = 0;

        var wait = WaitAsync(shape, _ =>
        {
            insideAdd = true;
            cts.Cancel();

            Assert.AreEqual(0, removes);
            insideAdd = false;
        }, _ =>
        {
            Assert.IsFalse(insideAdd);
            removes++;
        }, token: cts.Token);

        await Assert.ThrowsAsync<OperationCanceledException>(() => wait.WaitAsync(s_testTimeout));

        Assert.AreEqual(1, removes);
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(2, false)]
    [DataRow(0, true)]
    [DataRow(2, true)]
    [DataRow(1, false)]
    [DataRow(3, false)]
    [DataRow(1, true)]
    [DataRow(3, true)]
    public async Task SubscriptionFailureAttemptsCleanupAndOverridesEvent(int shape, bool attachFirst)
    {
        Action? attached = null;
        var failure = new InvalidOperationException("subscription");
        var removes = 0;

        var wait = WaitAsync(shape, h =>
        {
            if (attachFirst)
            {
                attached = h;
                h();
            }

            throw failure;
        }, _ =>
        {
            attached = null;
            removes++;
        });

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() => wait.WaitAsync(s_testTimeout));
        Assert.AreSame(failure, actual);
        Assert.IsTrue(wait.IsFaulted);

        Assert.IsNull(attached);
        Assert.AreEqual(1, removes);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(1)]
    [DataRow(3)]
    public async Task CombinedAccessorFailuresPreserveBothExceptions(int shape)
    {
        var addFailure = new InvalidOperationException("add");
        var removeFailure = new ArgumentException("remove");

        var wait = WaitAsync(shape, _ => throw addFailure, _ => throw removeFailure);

        var actual = await Assert.ThrowsAsync<AggregateException>(() => wait.WaitAsync(s_testTimeout));
        CollectionAssert.AreEqual(new Exception[] { addFailure, removeFailure }, actual.InnerExceptions.ToArray());
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(2, 0)]
    [DataRow(0, 1)]
    [DataRow(2, 1)]
    [DataRow(0, 2)]
    [DataRow(2, 2)]
    [DataRow(1, 0)]
    [DataRow(3, 0)]
    [DataRow(1, 1)]
    [DataRow(3, 1)]
    [DataRow(1, 2)]
    [DataRow(3, 2)]
    public async Task CleanupFailureOverridesEventTimeoutAndCancellation(int shape, int outcome)
    {
        using var cts = new CancellationTokenSource();
        Action? callback = null;
        var removes = 0;
        var failure = new OperationCanceledException("accessor failure is a fault");
        var timeout = outcome == 1 ? TimeSpan.FromMilliseconds(10) : Timeout.InfiniteTimeSpan;

        var wait = WaitAsync(shape, h => callback = h, _ =>
        {
            removes++;
            throw failure;
        }, timeout, cts.Token);

        if (outcome == 0)
            callback!();
        if (outcome == 2)
            cts.Cancel();

        var actual = await Assert.ThrowsAsync<OperationCanceledException>(() => wait.WaitAsync(s_testTimeout));
        Assert.AreSame(failure, actual);
        Assert.IsTrue(wait.IsFaulted);

        Assert.AreEqual(1, removes);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(1)]
    [DataRow(3)]
    public async Task CancellationExceptionFromSubscriptionIsFaulted(int shape)
    {
        var failure = new OperationCanceledException("add");

        var wait = WaitAsync(shape, _ => throw failure, _ => { });

        var actual = await Assert.ThrowsAsync<OperationCanceledException>(() => wait);
        Assert.AreSame(failure, actual);
        Assert.IsTrue(wait.IsFaulted);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(1)]
    [DataRow(3)]
    public async Task ReentrantCleanupAndIndependentWaitAreSafe(int shape)
    {
        using var cts = new CancellationTokenSource();
        Action? callback = null;
        Task<bool>? nested = null;
        var removes = 0;

        var wait = WaitAsync(shape, h => callback = h, _ =>
        {
            removes++;
            callback!();
            cts.Cancel();

            nested = WaitAsync(shape, h => h(), _ => { });
        }, token: cts.Token);

        callback!();

        Assert.IsTrue(await wait.WaitAsync(s_testTimeout));

        Assert.IsNotNull(nested);
        Assert.IsTrue(await nested.WaitAsync(s_testTimeout));

        Assert.AreEqual(1, removes);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(1)]
    [DataRow(3)]
    public async Task ConcurrentSignalsAndLateCallbacksHaveOneCleanup(int shape)
    {
        for (var iteration = 0; iteration < 100; iteration++)
        {
            using var cts = new CancellationTokenSource();
            Action? callback = null;
            var removes = 0;
            var wait = WaitAsync(shape, h => callback = h, _ => Interlocked.Increment(ref removes), TimeSpan.FromMilliseconds(1), cts.Token);

            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var event1 = Task.Run(async () =>
            {
                await start.Task;
                callback!();
            });
            var event2 = Task.Run(async () =>
            {
                await start.Task;
                callback!();
            });
            var cancellation = Task.Run(async () =>
            {
                await start.Task;
                cts.Cancel();
            });

            start.SetResult();
            await Task.WhenAll(event1, event2, cancellation).WaitAsync(s_testTimeout);

            try
            {
                await wait.WaitAsync(s_testTimeout);
            }
            catch (OperationCanceledException ex)
            {
                Assert.AreEqual(cts.Token, ex.CancellationToken);
            }

            callback!();
            Assert.AreEqual(1, removes);
        }
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(2, 0)]
    [DataRow(0, 1)]
    [DataRow(2, 1)]
    [DataRow(0, 2)]
    [DataRow(2, 2)]
    [DataRow(1, 0)]
    [DataRow(3, 0)]
    [DataRow(1, 1)]
    [DataRow(3, 1)]
    [DataRow(1, 2)]
    [DataRow(3, 2)]
    public async Task CapturedContextOwnsCleanupAndTaskWaitsForIt(int shape, int outcome)
    {
        using var cts = new CancellationTokenSource();
        var context = new QueuedContext();
        var previous = SynchronizationContext.Current;
        var timeout = outcome == 1 ? TimeSpan.FromMilliseconds(10) : Timeout.InfiniteTimeSpan;

        var removes = 0;
        Action? callback = null;
        Task<bool> wait;

        try
        {
            SynchronizationContext.SetSynchronizationContext(context);

            wait = WaitAsync(shape, h => callback = h, _ =>
            {
                Assert.AreSame(context, SynchronizationContext.Current);
                removes++;
            }, timeout, cts.Token);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        if (outcome == 0)
            callback!();
        if (outcome == 2)
            cts.Cancel();

        await context.Posted.Task.WaitAsync(s_testTimeout);
        Assert.IsFalse(wait.IsCompleted);
        Assert.AreEqual(0, removes);

        context.Drain();

        if (outcome == 2)
            await Assert.ThrowsAsync<OperationCanceledException>(() => wait.WaitAsync(s_testTimeout));
        else
            Assert.AreEqual(outcome == 0, await wait.WaitAsync(s_testTimeout));

        Assert.AreEqual(1, removes);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public async Task SynchronousSignalBeforeAttachmentStillDetachesAfterAdd(int shape)
    {
        Action? attached = null;
        var insideAdd = false;
        var removes = 0;

        var wait = WaitAsync(shape, h =>
        {
            insideAdd = true;
            h();

            attached = h;
            insideAdd = false;
        }, h =>
        {
            Assert.IsFalse(insideAdd);
            Assert.AreSame(attached, h);

            attached = null;
            removes++;
        });

        Assert.IsTrue(await wait.WaitAsync(s_testTimeout));

        Assert.IsNull(attached);
        Assert.AreEqual(1, removes);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public async Task ConsumerContinuationDoesNotRunInsideTheEventCallback(int shape)
    {
        using var insideEvent = new ThreadLocal<bool>();
        Action? callback = null;

        var wait = WaitAsync(shape, h => callback = h, _ => { });
        var continuation = wait.ContinueWith(_ => Assert.IsFalse(insideEvent.Value),
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        insideEvent.Value = true;
        try
        {
            callback!();
        }
        finally
        {
            insideEvent.Value = false;
        }

        await continuation.WaitAsync(s_testTimeout);
        Assert.IsTrue(await wait);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FailingDispatchFaultsTaskWithoutWrongContextCleanup(bool enqueueFirst)
    {
        var context = new QueuedContext { ThrowAfterEnqueue = enqueueFirst, ThrowBeforeEnqueue = !enqueueFirst };
        var previous = SynchronizationContext.Current;

        var removes = 0;
        Action? callback = null;
        Task<bool> wait;

        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            wait = WaitAsync(0, h => callback = h, _ => removes++);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        callback!();

        await Assert.ThrowsAsync<InvalidOperationException>(() => wait.WaitAsync(s_testTimeout));

        context.Drain();
        Assert.AreEqual(0, removes);
    }

    // Each adapter exposes the same controllable callback to the lifecycle tests.
    private static Task<bool> WaitAsync(int shape, Action<Action> add, Action<Action> remove, TimeSpan? timeout = null, CancellationToken token = default)
    {
        if (shape == 0)
            return EventAwaiter.WaitForEventAsync(add, remove, timeout ?? Timeout.InfiniteTimeSpan, token);

        Action? invoke = null;

        if (shape == 2)
            return AsBooleanAsync(EventAwaiter.WaitForEventAsync<int>((Action<int> h) =>
            {
                invoke = () => h(42);
                add(invoke);
            }, _ => remove(invoke!), timeout ?? Timeout.InfiniteTimeSpan, token), token);

        if (shape == 3)
            return AsBooleanAsync(EventAwaiter.WaitForEventAsync<EventArgs>((EventHandler<EventArgs> h) =>
            {
                invoke = () => h(null, EventArgs.Empty);
                add(invoke);
            }, _ => remove(invoke!), timeout ?? Timeout.InfiniteTimeSpan, token), token);

        return EventAwaiter.WaitForEventAsync((EventHandler h) =>
        {
            invoke = () => h(null, EventArgs.Empty);
            add(invoke);
        }, _ => remove(invoke!), timeout ?? Timeout.InfiniteTimeSpan, token);
    }

    private static Task<bool> AsBooleanAsync<T>(Task<EventWaitResult<T>> task, CancellationToken token)
    {
        // An accessor that throws OperationCanceledException must still produce a faulted task.
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = task.ContinueWith(done =>
        {
            if (done.IsFaulted)
                completion.SetException(done.Exception!.InnerExceptions);
            else if (done.IsCanceled)
                completion.SetCanceled(token);
            else
                completion.SetResult(done.Result.Occurred);
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        return completion.Task;
    }

    private sealed class QueuedContext : SynchronizationContext
    {
        internal TaskCompletionSource Posted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool ThrowBeforeEnqueue { get; init; }
        internal bool ThrowAfterEnqueue { get; init; }

        private readonly ConcurrentQueue<Action> _callbacks = new();

        public override void Post(SendOrPostCallback d, object? state)
        {
            if (ThrowBeforeEnqueue)
                throw new InvalidOperationException("dispatch");

            _callbacks.Enqueue(() => d(state));
            Posted.TrySetResult();

            if (ThrowAfterEnqueue)
                throw new InvalidOperationException("dispatch");
        }

        internal void Drain()
        {
            var previous = Current;

            try
            {
                SetSynchronizationContext(this);

                while (_callbacks.TryDequeue(out var callback))
                    callback();
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }
    }
}

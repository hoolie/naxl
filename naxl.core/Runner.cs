namespace Naxl.Core;

/// <summary>
/// Evaluates fetch programs by repeatedly executing blocked request batches until a final value is produced.
/// </summary>
public static class Runner
{
    /// <summary>
    /// Executes a fetch program using a batch handler.
    /// </summary>
    /// <typeparam name="Res">The final result type of the program.</typeparam>
    /// <param name="program">The fetch program to execute.</param>
    /// <param name="handler">The batch handler responsible for fulfilling blocked requests.</param>
    /// <param name="cancellationToken">A token used to cancel execution.</param>
    /// <returns>The final program result.</returns>
    public static async Task<Res> Execute<Res>(
        Fetch<Res> program,
        IRequestBatchHandler handler,
        CancellationToken cancellationToken = default)

    {
        var runtime = new InMemoryRuntime();
        var scheduler = new Scheduler<Res>(runtime);
        scheduler.Enqueue(Continuation.Suspend(() => program(runtime)));

        while (true)
            switch (scheduler.Advance())
            {
                case Completed<Res>(var value):
                    return value;
                case Dispatching<Res>(var requests):
                    await scheduler.Dispatch(
                        requests,
                        batch => handler.ExecuteBatchAsync(batch, runtime, cancellationToken),
                        cancellationToken);
                    break;
                case Waiting<Res>:
                    throw new InvalidOperationException("Scheduler is waiting without dispatchable requests.");
                case Runnable<Res>:
                    throw new InvalidOperationException("Scheduler has no runnable jobs or pending requests.");
                default:
                    throw new ArgumentOutOfRangeException();
            }
    }

    /// <summary>
    /// Executes a homogeneous fetch program using a simple request function for one request type.
    /// </summary>
    /// <typeparam name="Res">The final result type of the program.</typeparam>
    /// <typeparam name="T">The response type returned by the request function.</typeparam>
    /// <param name="program">The fetch program to execute.</param>
    /// <param name="fetch">The function used to resolve individual requests.</param>
    /// <returns>The final program result.</returns>
    public static async Task<Res> Execute<Res, T>(
        Fetch<Res> program,
        Func<IRequest<T>, Task<T>> fetch)
    {
        var runtime = new InMemoryRuntime();
        var scheduler = new Scheduler<Res>(runtime);
        scheduler.Enqueue(Continuation.Suspend(() => program(runtime)));

        while (true)
            switch (scheduler.Advance())
            {
                case Completed<Res>(var value):
                    return value;
                case Dispatching<Res>(var requests):
                    await scheduler.Dispatch(requests, async batch =>
                    {
                        var results = batch.Select(async req =>
                        {
                            try
                            {
                                runtime.Succeed(req, await fetch((IRequest<T>)req));
                            }
                            catch (Exception ex)
                            {
                                runtime.Fail(req, ex);
                            }
                        });

                        await Task.WhenAll(results);
                    });
                    break;
                case Waiting<Res>:
                    throw new InvalidOperationException("Scheduler is waiting without dispatchable requests.");
                case Runnable<Res>:
                    throw new InvalidOperationException("Scheduler has no runnable jobs or pending requests.");
                default:
                    throw new ArgumentOutOfRangeException();
            }
    }

    private sealed class Scheduler<Res>(IRuntime runtime)
    {
        private readonly Queue<Job> _runQueue = new();
        private readonly Dictionary<IVar, List<WaitingJob>> _waiters = [];
        private readonly Dictionary<IRequest, IVar> _pendingRequests = [];

        public void Enqueue(Continuation<Res> continuation) => _runQueue.Enqueue(new ReadyJob(continuation));

        public SchedulerState<Res> Advance()
        {
            while (_runQueue.Count > 0)
            {
                switch (_runQueue.Dequeue().Resume())
                {
                    case Done<Res>(var value):
                        return new Completed<Res>(value);

                    case Throw<Res>(var exception):
                        throw exception;

                    case Blocked<Res>(var requests):
                        RegisterBlockedRequests(requests);
                        break;

                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }

            return _pendingRequests.Count > 0
                ? new Dispatching<Res>(_pendingRequests.Keys.ToArray())
                : _waiters.Count > 0
                    ? new Waiting<Res>()
                    : new Runnable<Res>();
        }

        public async Task Dispatch(
            IReadOnlyList<IRequest> requests,
            Func<IReadOnlyList<IRequest>, Task> execute,
            CancellationToken cancellationToken = default)
        {
            _pendingRequests.Clear();

            await execute(requests);

            cancellationToken.ThrowIfCancellationRequested();

            WakeCompleted(requests);
        }

        private void RegisterBlockedRequests(IReadOnlyList<BlockedRequest<Res>> requests)
        {
            foreach (var request in requests)
            {
                if (request.IVar.IsCompleted)
                {
                    Enqueue(request.Continuation);
                    continue;
                }

                _pendingRequests[request.IVar.Request] = request.IVar;

                var job = new WaitingJob(request.IVar, request.Continuation);

                if (!_waiters.TryGetValue(request.IVar, out var jobs))
                {
                    jobs = [];
                    _waiters.Add(request.IVar, jobs);
                }

                jobs.Add(job);
            }
        }

        private void WakeCompleted(IReadOnlyList<IRequest> batch)
        {
            var pendingBatch = new HashSet<IRequest>(batch);

            while (runtime.TakeCompleted() is Some<RequestCompletion> completed)
            {
                pendingBatch.Remove(completed.Value.Request);

                if (!_waiters.Remove(completed.Value.IVar, out var jobs))
                    continue;

                foreach (var job in jobs)
                    _runQueue.Enqueue(job.Ready());
            }

            if (pendingBatch.Count > 0)
                throw new InvalidOperationException(
                    $"Requests completed without publishing results: {string.Join(", ", pendingBatch)}.");
        }

        private abstract record Job
        {
            public abstract FetchStep<Res> Resume();
        }

        private sealed record ReadyJob(Continuation<Res> Continuation) : Job
        {
            public override FetchStep<Res> Resume() => Continuation.Resume();
        }

        private sealed record WaitingJob(IVar IVar, Continuation<Res> Continuation)
        {
            public ReadyJob Ready() => new(Continuation);
        }
    }

    private abstract record SchedulerState<T>;

    private sealed record Runnable<T> : SchedulerState<T>;

    private sealed record Waiting<T> : SchedulerState<T>;

    private sealed record Dispatching<T>(IReadOnlyList<IRequest> Requests) : SchedulerState<T>;

    private sealed record Completed<T>(T Value) : SchedulerState<T>;
}

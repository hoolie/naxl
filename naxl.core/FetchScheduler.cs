namespace Naxl.Core;

internal sealed class FetchScheduler<Res>(IRuntime runtime)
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

internal abstract record SchedulerState<T>;

internal sealed record Runnable<T> : SchedulerState<T>;

internal sealed record Waiting<T> : SchedulerState<T>;

internal sealed record Dispatching<T>(IReadOnlyList<IRequest> Requests) : SchedulerState<T>;

internal sealed record Completed<T>(T Value) : SchedulerState<T>;

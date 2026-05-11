namespace Naxl.Core;

internal sealed class FetchScheduler<Res>(IRuntime runtime, Action<FetchSchedulerSnapshot>? observe = null)
{
    private readonly SchedulerQueues _queues = new();

    public void Enqueue(Continuation<Res> continuation)
    {
        _queues.Enqueue(new ReadyJob(continuation));
        Report("enqueued");
    }

    public SchedulerState<Res> Advance()
    {
        while (_queues.TryDequeueReady() is { } job)
        {
                switch (job.Resume())
                {
                    case Done<Res>(var value):
                        Report("completed");
                        return new Completed<Res>(value);

                case Throw<Res>(var exception):
                    throw exception;

                    case Blocked<Res>(var requests):
                        RegisterBlockedRequests(requests);
                        Report("blocked");
                        break;

                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        if (_queues.HasPending)
        {
            Report("dispatching");
            return new Dispatching<Res>(_queues.GetPendingBatch());
        }

        if (_queues.HasWaiters)
        {
            Report("waiting");
            return new Waiting<Res>();
        }

        Report("idle");
        return new Runnable<Res>();
    }

    public async Task Dispatch(
        IReadOnlyList<IRequest> requests,
        Func<IReadOnlyList<IRequest>, Task> execute,
        CancellationToken cancellationToken = default)
    {
        Report("dispatch-start");
        _queues.ClearPending();

        await execute(requests);

        cancellationToken.ThrowIfCancellationRequested();

        WakeCompleted(requests);
        Report("dispatch-complete");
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

            _queues.MarkPending(request.IVar);
            _queues.AddWaiter(new WaitingJob(request.IVar, request.Continuation));
        }
    }

    private void WakeCompleted(IReadOnlyList<IRequest> batch)
    {
        var pendingBatch = new HashSet<IRequest>(batch);

        while (runtime.TakeCompleted() is Some<RequestCompletion> completed)
        {
            pendingBatch.Remove(completed.Value.Request);

            foreach (var job in _queues.ReleaseWaiters(completed.Value.IVar))
                _queues.Enqueue(job.Ready());
        }

        if (pendingBatch.Count > 0)
            throw new InvalidOperationException(
                $"Requests completed without publishing results: {string.Join(", ", pendingBatch)}.");
    }

    private void Report(string phase) =>
        observe?.Invoke(new FetchSchedulerSnapshot(
            phase,
            _queues.RunnableJobs,
            _queues.WaitingCells,
            _queues.PendingRequests));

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

    private sealed class SchedulerQueues
    {
        private readonly Queue<Job> _runQueue = new();
        private readonly Dictionary<IVar, List<WaitingJob>> _waiters = [];
        private readonly Dictionary<IRequest, IVar> _pendingRequests = [];

        public bool HasPending => _pendingRequests.Count > 0;

        public bool HasWaiters => _waiters.Count > 0;

        public int RunnableJobs => _runQueue.Count;

        public int WaitingCells => _waiters.Count;

        public int PendingRequests => _pendingRequests.Count;

        public void Enqueue(Job job) => _runQueue.Enqueue(job);

        public Job? TryDequeueReady() => _runQueue.Count > 0 ? _runQueue.Dequeue() : null;

        public IReadOnlyList<IRequest> GetPendingBatch() => _pendingRequests.Keys.ToArray();

        public void ClearPending() => _pendingRequests.Clear();

        public void MarkPending(IVar ivar) => _pendingRequests[ivar.Request] = ivar;

        public void AddWaiter(WaitingJob job)
        {
            if (!_waiters.TryGetValue(job.IVar, out var jobs))
            {
                jobs = [];
                _waiters.Add(job.IVar, jobs);
            }

            jobs.Add(job);
        }

        public IReadOnlyList<WaitingJob> ReleaseWaiters(IVar ivar) =>
            _waiters.Remove(ivar, out var jobs) ? jobs : [];
    }
}

internal abstract record SchedulerState<T>;

internal sealed record Runnable<T> : SchedulerState<T>;

internal sealed record Waiting<T> : SchedulerState<T>;

internal sealed record Dispatching<T>(IReadOnlyList<IRequest> Requests) : SchedulerState<T>;

internal sealed record Completed<T>(T Value) : SchedulerState<T>;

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
    /// <param name="runtime">An optional runtime to execute against. Pass one in to inspect the request/result cells after execution.</param>
    /// <returns>The final program result.</returns>
    public static async Task<Res> Execute<Res>(
        Fetch<Res> program,
        IRequestBatchHandler handler,
        Action<FetchSchedulerSnapshot>? observe = null,
        CancellationToken cancellationToken = default,
        IRuntime? runtime = null)

    {
        var executionRuntime = runtime ?? new InMemoryRuntime();
        var scheduler = new FetchScheduler<Res>(executionRuntime, observe);
        var inFlightDispatches = new List<DispatchHandle>();
        scheduler.Enqueue(Continuation.Suspend(() => program(executionRuntime)));

        while (true)
            switch (scheduler.Advance())
            {
                case Completed<Res>(var value):
                    await AwaitOutstandingDispatches(inFlightDispatches, scheduler);
                    return value;
                case Dispatching<Res>(var requests):
                    inFlightDispatches.Add(new DispatchHandle(
                        requests,
                        scheduler.StartDispatch(
                            requests,
                            batch => handler.ExecuteBatchAsync(batch, executionRuntime, cancellationToken))));
                    break;
                case Waiting<Res>:
                    if (inFlightDispatches.Count == 0)
                        throw new InvalidOperationException("Scheduler is waiting without dispatchable requests.");

                    await WaitForActivity(executionRuntime, inFlightDispatches, scheduler, cancellationToken);
                    break;
                case Runnable<Res>:
                    if (inFlightDispatches.Count == 0)
                        throw new InvalidOperationException("Scheduler has no runnable jobs or pending requests.");

                    await WaitForActivity(executionRuntime, inFlightDispatches, scheduler, cancellationToken);
                    break;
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
    /// <param name="runtime">An optional runtime to execute against. Pass one in to inspect the request/result cells after execution.</param>
    /// <returns>The final program result.</returns>
    public static async Task<Res> Execute<Res, T>(
        Fetch<Res> program,
        Func<IRequest<T>, Task<T>> fetch,
        Action<FetchSchedulerSnapshot>? observe = null,
        IRuntime? runtime = null)
    {
        var executionRuntime = runtime ?? new InMemoryRuntime();
        var scheduler = new FetchScheduler<Res>(executionRuntime, observe);
        var inFlightDispatches = new List<DispatchHandle>();
        scheduler.Enqueue(Continuation.Suspend(() => program(executionRuntime)));

        while (true)
            switch (scheduler.Advance())
            {
                case Completed<Res>(var value):
                    await AwaitOutstandingDispatches(inFlightDispatches, scheduler);
                    return value;
                case Dispatching<Res>(var requests):
                    inFlightDispatches.Add(new DispatchHandle(
                        requests,
                        scheduler.StartDispatch(
                        requests,
                        async batch =>
                        {
                            var results = batch.Select(async req =>
                            {
                                try
                                {
                                    executionRuntime.Succeed(req, await fetch((IRequest<T>)req));
                                }
                                catch (Exception ex)
                                {
                                    executionRuntime.Fail(req, ex);
                                }
                            });

                            await Task.WhenAll(results);
                        })));
                    break;
                case Waiting<Res>:
                    if (inFlightDispatches.Count == 0)
                        throw new InvalidOperationException("Scheduler is waiting without dispatchable requests.");

                    await WaitForActivity(executionRuntime, inFlightDispatches, scheduler, CancellationToken.None);
                    break;
                case Runnable<Res>:
                    if (inFlightDispatches.Count == 0)
                        throw new InvalidOperationException("Scheduler has no runnable jobs or pending requests.");

                    await WaitForActivity(executionRuntime, inFlightDispatches, scheduler, CancellationToken.None);
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
    }

    private static async Task WaitForActivity<Res>(
        IRuntime runtime,
        List<DispatchHandle> inFlightDispatches,
        FetchScheduler<Res> scheduler,
        CancellationToken cancellationToken)
    {
        var completionTask = runtime.WaitForCompletionAsync(cancellationToken).AsTask();
        var dispatchTasks = inFlightDispatches.Select(handle => handle.Task).ToArray();
        var completedTask = await Task.WhenAny([completionTask, .. dispatchTasks]);

        if (completedTask == completionTask)
            return;

        var completedDispatches = inFlightDispatches
            .Where(handle => handle.Task.IsCompleted)
            .ToArray();

        foreach (var dispatch in completedDispatches)
        {
            await dispatch.Task;
            scheduler.CompleteDispatch(dispatch.Requests);
            inFlightDispatches.Remove(dispatch);
        }
    }

    private static async Task AwaitOutstandingDispatches<Res>(
        List<DispatchHandle> inFlightDispatches,
        FetchScheduler<Res> scheduler)
    {
        while (inFlightDispatches.Count > 0)
        {
            await Task.WhenAny(inFlightDispatches.Select(handle => handle.Task));
            var completedDispatches = inFlightDispatches
                .Where(handle => handle.Task.IsCompleted)
                .ToArray();

            foreach (var completed in completedDispatches)
            {
                await completed.Task;
                scheduler.CompleteDispatch(completed.Requests);
                inFlightDispatches.Remove(completed);
            }
        }
    }

    private sealed record DispatchHandle(IReadOnlyList<IRequest> Requests, Task Task);

}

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
        Action<FetchSchedulerSnapshot>? observe = null,
        CancellationToken cancellationToken = default)

    {
        var runtime = new InMemoryRuntime();
        var scheduler = new FetchScheduler<Res>(runtime, observe);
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
        Func<IRequest<T>, Task<T>> fetch,
        Action<FetchSchedulerSnapshot>? observe = null)
    {
        var runtime = new InMemoryRuntime();
        var scheduler = new FetchScheduler<Res>(runtime, observe);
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

}

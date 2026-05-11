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
        var step = program(runtime);
        while (true)
            switch (step)
            {
                case Done<Res>(var value):
                    return value;

                case Throw<Res>(var exception):
                    throw exception;

                case Blocked<Res>(var requests):


                    var missingRequests =
                        requests.Select(request => request.IVar)
                            .Where(ivar => !ivar.IsCompleted)
                            .Select(ivar => ivar.Request)
                            .Distinct()
                            .ToArray();
                    await handler.ExecuteBatchAsync(missingRequests, runtime, cancellationToken);

                    step = requests[0].Continuation();
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(step));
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
        var step = program(runtime);
        while (true)
            switch (step)
            {
                case Done<Res>(var value):
                    return value;

                case Throw<Res>(var exception):
                    throw exception;

                case Blocked<Res>(var requests):


                    var results =
                        requests.Select(request => request.IVar)
                            .Where(ivar => !ivar.IsCompleted)
                            .Select(ivar => ivar.Request)
                            .Distinct()
                            .Select(async req =>
                            {
                                try
                                {
                                    runtime.Add(req, await fetch((IRequest<T>)req));
                                }
                                catch (Exception ex)
                                {
                                    runtime.Fail(req, ex);
                                }
                            });
                    await Task.WhenAll(results);

                    step = requests[0].Continuation();
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(step));
            }
    }
}

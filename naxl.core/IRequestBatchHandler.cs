namespace Naxl.Core;

/// <summary>
/// Executes a collected request batch and stores the resulting values in the runtime.
/// </summary>
public interface IRequestBatchHandler
{
    /// <summary>
    /// Executes the supplied requests and writes the resulting values into <paramref name="runtime"/>.
    /// </summary>
    /// <param name="requests">The batch of pending requests.</param>
    /// <param name="runtime">The runtime cache that should receive the results.</param>
    /// <param name="cancellationToken">A token used to cancel batch execution.</param>
    /// <returns>A task that completes when the batch has been executed.</returns>
    Task ExecuteBatchAsync(
        IReadOnlyList<IRequest> requests,
        IRuntime runtime,
        CancellationToken cancellationToken = default);
}
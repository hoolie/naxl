namespace Naxl.Core;

/// <summary>
/// Executes a collected request batch and publishes request completions back to the runtime.
/// </summary>
public interface IRequestBatchHandler
{
    /// <summary>
    /// Executes the supplied requests and publishes the resulting completions into <paramref name="completionSink"/>.
    /// </summary>
    /// <param name="requests">The batch of pending requests.</param>
    /// <param name="completionSink">The sink that receives successful or failed completions.</param>
    /// <param name="cancellationToken">A token used to cancel batch execution.</param>
    /// <returns>A task that completes when the batch has been executed.</returns>
    Task ExecuteBatchAsync(
        IReadOnlyList<IRequest> requests,
        IRequestCompletionSink completionSink,
        CancellationToken cancellationToken = default);
}

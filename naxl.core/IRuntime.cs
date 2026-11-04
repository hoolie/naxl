using Naxl.Core.Utils;

namespace Naxl.Core;

/// <summary>
/// Mutable runtime store used while executing a fetch program.
/// It acts as the request result cache shared across evaluation rounds.
/// </summary>
public interface IRuntime : IRequestCompletionSink
{
    /// <summary>
    /// Gets the shared request cell for a request, creating it if necessary.
    /// </summary>
    /// <param name="key">The request to look up.</param>
    /// <returns>The shared request cell.</returns>
    IVar GetOrAdd(IRequest key);

    /// <summary>
    /// Gets a snapshot of all request cells created during execution, in creation order.
    /// This is the observable view of the runtime's request/result cache.
    /// </summary>
    IReadOnlyList<IVar> Cells { get; }

    /// <summary>
    /// Dequeues the next typed request completion, if any.
    /// </summary>
    Option<RequestCompletion> TakeCompleted();

    /// <summary>
    /// Waits until at least one request completion has been published.
    /// </summary>
    ValueTask WaitForCompletionAsync(CancellationToken cancellationToken = default);
}

namespace Naxl.Core;

/// <summary>
/// Mutable runtime store used while executing a fetch program.
/// It acts as the request result cache shared across evaluation rounds.
/// </summary>
public interface IRuntime
{
    /// <summary>
    /// Gets the shared request cell for a request, creating it if necessary.
    /// </summary>
    /// <param name="key">The request to look up.</param>
    /// <returns>The shared request cell.</returns>
    IVar GetOrAdd(IRequest key);

    /// <summary>
    /// Stores the resolved value for a request.
    /// </summary>
    /// <param name="key">The request that was resolved.</param>
    /// <param name="value">The resolved response value, which may be null.</param>
    void Add(IRequest key, object? value);

    /// <summary>
    /// Stores the failure for a request.
    /// </summary>
    /// <param name="key">The request that failed.</param>
    /// <param name="exception">The failure raised while resolving the request.</param>
    void Fail(IRequest key, Exception exception);

    /// <summary>
    /// Dequeues the next completed request cell, if any.
    /// </summary>
    Option<IVar> TakeCompleted();
}

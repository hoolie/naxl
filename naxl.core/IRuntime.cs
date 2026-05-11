namespace Naxl.Core;

/// <summary>
/// Mutable runtime store used while executing a fetch program.
/// It acts as the request result cache shared across evaluation rounds.
/// </summary>
public interface IRuntime
{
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
    /// Attempts to retrieve a previously stored result for a request.
    /// </summary>
    /// <param name="key">The request to look up.</param>
    /// <returns>
    /// A populated option when the request has already been resolved; otherwise an empty option.
    /// </returns>
    Option<RequestResult> TryGetResult(IRequest key);
}

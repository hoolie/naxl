namespace Naxl.Core;

/// <summary>
/// Publishes per-request completions back to the fetch runtime.
/// </summary>
public interface IRequestCompletionSink
{
    /// <summary>
    /// Publishes a successful request result.
    /// </summary>
    void Succeed(IRequest key, object? value);

    /// <summary>
    /// Publishes a failed request result.
    /// </summary>
    void Fail(IRequest key, Exception exception);
}

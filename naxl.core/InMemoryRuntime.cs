namespace Naxl.Core;

/// <summary>
/// Default in-memory implementation of <see cref="IRuntime"/>.
/// </summary>
public class InMemoryRuntime : IRuntime
{
    private readonly Dictionary<IRequest, RequestResult> _dict = new();

    /// <inheritdoc />
    public void Add(IRequest key, object? value) => _dict.Add(key, new RequestSuccess(value));

    /// <inheritdoc />
    public void Fail(IRequest key, Exception exception) => _dict.Add(key, new RequestFailure(exception));

    /// <inheritdoc />
    public Option<RequestResult> TryGetResult(IRequest key) =>
        _dict.TryGetValue(key, out var value)
            ? new Some<RequestResult>(value)
            : new None<RequestResult>();
}

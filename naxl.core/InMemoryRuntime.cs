namespace Naxl.Core;

/// <summary>
/// Default in-memory implementation of <see cref="IRuntime"/>.
/// </summary>
public class InMemoryRuntime : IRuntime
{
    private readonly Dictionary<IRequest, object?> _dict = new();

    /// <inheritdoc />
    public void Add(IRequest key, object? value) => _dict.Add(key, value);

    /// <inheritdoc />
    public Option<object?> TryGetResult(IRequest key) =>
        _dict.TryGetValue(key, out var value)
            ? new Some<object?>(value)
            : new None<object?>();
}

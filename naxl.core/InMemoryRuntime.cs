using Naxl.Core.Utils;

namespace Naxl.Core;

/// <summary>
/// Default in-memory implementation of <see cref="IRuntime"/>.
/// </summary>
public class InMemoryRuntime : IRuntime
{
    private readonly object _gate = new();
    private readonly SemaphoreSlim _completionSignal = new(0);
    private readonly Dictionary<IRequest, IVar> _dict = new();
    private readonly List<IVar> _order = new();
    private readonly Queue<RequestCompletion> _completed = new();

    /// <inheritdoc />
    public IReadOnlyList<IVar> Cells
    {
        get
        {
            lock (_gate)
                return _order.ToArray();
        }
    }

    /// <inheritdoc />
    public IVar GetOrAdd(IRequest key)
    {
        lock (_gate)
        {
            if (_dict.TryGetValue(key, out var ivar))
                return ivar;

            ivar = new IVar(key, completed =>
            {
                lock (_gate)
                    _completed.Enqueue(completed);

                _completionSignal.Release();
            });

            _dict.Add(key, ivar);
            _order.Add(ivar);
            return ivar;
        }
    }

    /// <inheritdoc />
    public void Succeed(IRequest key, object? value) => GetOrAdd(key).Succeed(value);

    /// <inheritdoc />
    public void Fail(IRequest key, Exception exception) => GetOrAdd(key).Fail(exception);

    /// <inheritdoc />
    public Option<RequestCompletion> TakeCompleted()
    {
        lock (_gate)
            return _completed.Count > 0
                ? new Some<RequestCompletion>(_completed.Dequeue())
                : new None<RequestCompletion>();
    }

    /// <inheritdoc />
    public ValueTask WaitForCompletionAsync(CancellationToken cancellationToken = default) =>
        new(_completionSignal.WaitAsync(cancellationToken));
}

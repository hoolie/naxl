using System;

namespace Naxl.Core;

/// <summary>
/// A mutable request cell shared by all computations waiting on the same request.
/// </summary>
public sealed class IVar
{
    private readonly Action<IVar> _onCompleted;
    private RequestResult? _result;

    public IVar(IRequest request, Action<IVar> onCompleted)
    {
        Request = request;
        _onCompleted = onCompleted;
    }

    public IRequest Request { get; }

    public bool IsCompleted => _result is not null;

    public Option<RequestResult> TryGetResult() =>
        _result is { } result
            ? new Some<RequestResult>(result)
            : new None<RequestResult>();

    public void Succeed(object? value) => Complete(new RequestSuccess(value));

    public void Fail(Exception exception) => Complete(new RequestFailure(exception));

    private void Complete(RequestResult result)
    {
        if (_result is not null)
            throw new InvalidOperationException($"Request '{Request}' is already completed.");

        _result = result;
        _onCompleted(this);
    }
}

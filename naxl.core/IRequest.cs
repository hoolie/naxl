namespace Naxl.Core;

/// <summary>
/// Untyped request marker interface used for runtime bookkeeping and batching.
/// </summary>
public interface IRequest
{
}

/// <summary>
/// Typed request marker interface.
/// </summary>
/// <typeparam name="TResponse">The response type produced when the request is executed.</typeparam>
public interface IRequest<out TResponse> : IRequest
{
}
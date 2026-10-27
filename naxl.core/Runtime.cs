using Naxl.Core.Utils;

namespace Naxl.Core;

public static class Runtime
{
    public static Option<RequestResult<T>> TryGetResult<T>(this IVar ivar) =>
        Option.Map<RequestResult, RequestResult<T>>(ivar.TryGetResult(), result => result switch
        {
            RequestSuccess success => new RequestSuccess<T>((T)success.Value!),
            RequestFailure failure => new RequestFailure<T>(failure.Exception),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        });

    public static FetchStep<T> Read<T>(this IVar ivar) =>
        ivar.TryGetResult<T>() switch
        {
            Some<RequestResult<T>>(RequestSuccess<T> success) => new Done<T>(success.Value),
            Some<RequestResult<T>>(RequestFailure<T> failure) => new Throw<T>(failure.Exception),
            None<RequestResult<T>> => new Blocked<T>([new BlockedRequest<T>(ivar, Continuation.Suspend(ivar.Read<T>))]),
            _ => throw new ArgumentOutOfRangeException(nameof(ivar))
        };
}

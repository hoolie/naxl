namespace Naxl.Core;

public static class Runtime
{
    public static Option<RequestResult<T>> TryGetResult<T>(this IRuntime runtime, IRequest req) =>
        Option.Map<RequestResult, RequestResult<T>>(runtime.TryGetResult(req), result => result switch
        {
            RequestSuccess success => new RequestSuccess<T>((T)success.Value!),
            RequestFailure failure => new RequestFailure<T>(failure.Exception),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        });
}

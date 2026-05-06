namespace Naxl.Core;

public static class Runtime
{
    public static Option<T> TryGetResult<T>(this IRuntime runtime, IRequest req) =>
        runtime.TryGetResult(req).Map(resp => (T)resp!);
}

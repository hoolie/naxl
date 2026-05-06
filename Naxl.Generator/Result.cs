namespace Naxl.Generator;

internal static class Result<T>
{
   internal static Result<T, TFailure> Failure<TFailure>(TFailure failure)  =>  new Failure<T, TFailure>(failure);
   internal static Result<TSuccess, T> Success<TSuccess>(TSuccess success)  =>  new Success<TSuccess, T>(success);
}
internal abstract record Result<TSuccess, TFailure>;

internal sealed record Success<TSuccess, TFailure>(TSuccess Value) : Result<TSuccess, TFailure>;

internal sealed record Failure<TSuccess, TFailure>(TFailure Error) : Result<TSuccess, TFailure>;

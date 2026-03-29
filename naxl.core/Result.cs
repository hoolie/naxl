namespace naxl.core;

public abstract record Result<TSuccess, TFailure>;
public record Success<TSuccess, TFailure>(TSuccess Value): Result<TSuccess, TFailure>;

public record Failure<TSuccess, TFailure>(TFailure Error): Result<TSuccess, TFailure>;

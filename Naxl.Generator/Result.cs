using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Naxl.Generator;

internal static class Result
{
    internal static Result<TSuccess, TFailure> Failure<TSuccess, TFailure>(TFailure failure) => new Failure<TSuccess, TFailure>(failure);
    internal static Result<TSuccess, TFailure> Success<TSuccess, TFailure>(TSuccess success) => new Success<TSuccess, TFailure>(success);

    internal static Result<ImmutableList<TSuccess>, ImmutableList<TFailure>> Collect<TSuccess, TFailure>(
        this IEnumerable<Result<TSuccess, TFailure>> results) =>
        results.Aggregate(
            Success<ImmutableList<TSuccess>, ImmutableList<TFailure>>(ImmutableList<TSuccess>.Empty),
            static (acc, result) =>
                (acc, result) switch
                {
                    (
                        Success<ImmutableList<TSuccess>, ImmutableList<TFailure>> successes,
                        Success<TSuccess, TFailure> success
                    ) => Success<ImmutableList<TSuccess>, ImmutableList<TFailure>>(successes.Value.Add(success.Value)),

                    (
                        Success<ImmutableList<TSuccess>, ImmutableList<TFailure>>,
                        Failure<TSuccess, TFailure> failure
                    ) => Failure<ImmutableList<TSuccess>, ImmutableList<TFailure>>(ImmutableList.Create(failure.Error)),

                    (
                        Failure<ImmutableList<TSuccess>, ImmutableList<TFailure>> failures,
                        Success<TSuccess, TFailure>
                    ) => failures,

                    (
                        Failure<ImmutableList<TSuccess>, ImmutableList<TFailure>> failures,
                        Failure<TSuccess, TFailure> next
                    ) => Failure<ImmutableList<TSuccess>, ImmutableList<TFailure>>(failures.Error.Add(next.Error)),

                    _ => throw new ArgumentOutOfRangeException(nameof(result))
                });
}

internal abstract record Result<TSuccess, TFailure>;

internal sealed record Success<TSuccess, TFailure>(TSuccess Value) : Result<TSuccess, TFailure>;

internal sealed record Failure<TSuccess, TFailure>(TFailure Error) : Result<TSuccess, TFailure>;

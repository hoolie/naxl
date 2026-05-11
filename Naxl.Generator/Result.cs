using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Naxl.Generator;

internal static class Result
{
    internal static Result<TSuccess, TFailure> Failure<TSuccess, TFailure>(TFailure failure) => new Failure<TSuccess, TFailure>(failure);
    internal static Result<TSuccess, TFailure> Success<TSuccess, TFailure>(TSuccess success) => new Success<TSuccess, TFailure>(success);

    internal static Result<TNextSuccess, TFailure> Map<TSuccess, TNextSuccess, TFailure>(
        this Result<TSuccess, TFailure> result,
        Func<TSuccess, TNextSuccess> map) =>
        result switch
        {
            Success<TSuccess, TFailure> success => Success<TNextSuccess, TFailure>(map(success.Value)),
            Failure<TSuccess, TFailure> failure => Failure<TNextSuccess, TFailure>(failure.Error),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };

    internal static Result<TNextSuccess, TFailure> Select<TSuccess, TNextSuccess, TFailure>(
        this Result<TSuccess, TFailure> result,
        Func<TSuccess, TNextSuccess> map) =>
        result.Map(map);

    internal static Result<TNextSuccess, TFailure> Bind<TSuccess, TNextSuccess, TFailure>(
        this Result<TSuccess, TFailure> result,
        Func<TSuccess, Result<TNextSuccess, TFailure>> next) =>
        result switch
        {
            Success<TSuccess, TFailure> success => next(success.Value),
            Failure<TSuccess, TFailure> failure => Failure<TNextSuccess, TFailure>(failure.Error),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };

    internal static Result<TSelectSuccess, TFailure> SelectMany<TSuccess, TNextSuccess, TSelectSuccess, TFailure>(
        this Result<TSuccess, TFailure> result,
        Func<TSuccess, Result<TNextSuccess, TFailure>> bind,
        Func<TSuccess, TNextSuccess, TSelectSuccess> project) =>
        result.Bind(value => bind(value).Map(next => project(value, next)));

    internal static Result<TSuccess, TNextFailure> MapError<TSuccess, TFailure, TNextFailure>(
        this Result<TSuccess, TFailure> result,
        Func<TFailure, TNextFailure> map) =>
        result switch
        {
            Success<TSuccess, TFailure> success => Success<TSuccess, TNextFailure>(success.Value),
            Failure<TSuccess, TFailure> failure => Failure<TSuccess, TNextFailure>(map(failure.Error)),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };

    internal static void Switch<TSuccess, TFailure>(
        this Result<TSuccess, TFailure> result,
        Action<TSuccess> onSuccess,
        Action<TFailure> onFailure)
    {
        switch (result)
        {
            case Success<TSuccess, TFailure> success:
                onSuccess(success.Value);
                return;
            case Failure<TSuccess, TFailure> failure:
                onFailure(failure.Error);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(result));
        }
    }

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

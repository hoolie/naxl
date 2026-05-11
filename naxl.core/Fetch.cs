using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Naxl.Core;

public delegate FetchStep<Res> Fetch<Res>(IRuntime runtime);

public static class Fetch
{
    /// <summary>
    /// Creates a fetch program for a single request.
    /// If the runtime already contains the response, the program completes immediately.
    /// Otherwise it blocks on the request and resumes after the response has been added.
    /// </summary>
    /// <typeparam name="T">The response type of the request.</typeparam>
    /// <param name="req">The request to execute.</param>
    /// <returns>A fetch program that resolves to the request response.</returns>
    public static Fetch<T> Request<T>(IRequest<T> req) =>
        runtime => Runtime.TryGetResult<T>(runtime, req) switch
        {
            Some<RequestResult<T>>(RequestSuccess<T> success) => new Done<T>(success.Value),
            Some<RequestResult<T>>(RequestFailure<T> failure) => new Throw<T>(failure.Exception),
            None<RequestResult<T>> => new Blocked<T>(
                new[] { req },
                () => Runtime.TryGetResult<T>(runtime, req) switch
                {
                    Some<RequestResult<T>>(RequestSuccess<T> success) => new Done<T>(success.Value),
                    Some<RequestResult<T>>(RequestFailure<T> failure) => new Throw<T>(failure.Exception),
                    _ => throw new ArgumentOutOfRangeException()
                }),

            _ => throw new ArgumentOutOfRangeException()
        };

    public static Fetch<T> Throw<T>(Exception exception) => _ => new Throw<T>(exception);

    /// <summary>
    /// Lifts a pure value into a completed fetch program.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="val">The value to wrap.</param>
    /// <returns>A fetch program that is already complete.</returns>
    public static Fetch<T> Done<T>(T val) => _ => new Done<T>(val);

    /// <summary>
    /// Maps the final result of a fetch program.
    /// </summary>
    /// <typeparam name="A">The source result type.</typeparam>
    /// <typeparam name="B">The mapped result type.</typeparam>
    /// <param name="a">The source fetch program.</param>
    /// <param name="f">The mapping function.</param>
    /// <returns>A fetch program producing the mapped result.</returns>
    public static Fetch<B> Map<A, B>(this Fetch<A> a, Func<A, B> f) => runtime => a(runtime).Map(f);

    /// <summary>
    /// Sequentially composes two fetch programs.
    /// </summary>
    /// <typeparam name="A">The source result type.</typeparam>
    /// <typeparam name="B">The result type of the bound computation.</typeparam>
    /// <param name="a">The source fetch program.</param>
    /// <param name="f">The continuation that builds the next fetch program from the first result.</param>
    /// <returns>A composed fetch program.</returns>
    public static Fetch<B> Bind<A, B>(this Fetch<A> a, Func<A, Fetch<B>> f) =>
        runtime => a(runtime).Bind(step => f(step)(runtime));

    /// <summary>
    /// Recovers from a failed fetch program.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="fetch">The source fetch program.</param>
    /// <param name="handler">The recovery continuation for a failure.</param>
    /// <returns>A fetch program that can recover from a failure.</returns>
    public static Fetch<T> Catch<T>(this Fetch<T> fetch, Func<Exception, Fetch<T>> handler) =>
        runtime => fetch(runtime).Catch(exception => handler(exception)(runtime));

    /// <summary>
    /// Recovers from a failed fetch program when the exception matches the requested type.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <typeparam name="TException">The exception type to recover from.</typeparam>
    /// <param name="fetch">The source fetch program.</param>
    /// <param name="handler">The typed recovery continuation.</param>
    /// <returns>A fetch program that recovers from matching failures.</returns>
    public static Fetch<T> Catch<T, TException>(this Fetch<T> fetch, Func<TException, Fetch<T>> handler)
        where TException : Exception =>
        fetch.Catch(exception =>
            exception is TException typed
                ? handler(typed)
                : Throw<T>(exception));

    /// <summary>
    /// Captures a fetch failure into a result value.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="fetch">The source fetch program.</param>
    /// <returns>A fetch program that yields either the value or the exception.</returns>
    public static Fetch<Result<T, Exception>> Try<T>(this Fetch<T> fetch) =>
        fetch.Map(value => (Result<T, Exception>)new Success<T, Exception>(value))
            .Catch(error => Done<Result<T, Exception>>(new Failure<T, Exception>(error)));

    /// <summary>
    /// Combines two fetch programs applicatively.
    /// Both programs are inspected against the same runtime so blocked requests can accumulate.
    /// </summary>
    /// <typeparam name="A">The result type of the first fetch.</typeparam>
    /// <typeparam name="B">The result type of the second fetch.</typeparam>
    /// <typeparam name="C">The combined result type.</typeparam>
    /// <param name="a">The first fetch program.</param>
    /// <param name="b">The second fetch program.</param>
    /// <param name="f">The function that combines both results.</param>
    /// <returns>A fetch program producing the combined result.</returns>
    public static Fetch<C> Zip<A, B, C>(this Fetch<A> a, Fetch<B> b, Func<A, B, C> f) =>
        runtime => a(runtime).Zip(b(runtime), f);

    /// <summary>
    /// LINQ query syntax alias for <see cref="Map{A,B}"/>.
    /// </summary>
    /// <typeparam name="A">The source result type.</typeparam>
    /// <typeparam name="B">The mapped result type.</typeparam>
    /// <param name="a">The source fetch program.</param>
    /// <param name="f">The projection function.</param>
    /// <returns>A fetch program producing the projected result.</returns>
    public static Fetch<B> Select<A, B>(this Fetch<A> a, Func<A, B> f) => runtime => a(runtime).Map(f);

    /// <summary>
    /// LINQ query syntax alias for monadic composition.
    /// </summary>
    /// <typeparam name="A">The source result type.</typeparam>
    /// <typeparam name="B">The intermediate result type.</typeparam>
    /// <typeparam name="C">The final projected result type.</typeparam>
    /// <param name="a">The source fetch program.</param>
    /// <param name="bind">The binder that produces the next fetch program.</param>
    /// <param name="merge">The projection that combines the outer and inner results.</param>
    /// <returns>A composed fetch program suitable for LINQ query syntax.</returns>
    public static Fetch<C> SelectMany<A, B, C>(this Fetch<A> a, Func<A, Fetch<B>> bind, Func<A, B, C> merge) =>
        a.Bind(_a => bind(_a).Map(_b => merge(_a, _b)));

    /// <summary>
    /// Traverses the source sequence, applies a fetch-producing function to each element,
    /// and accumulates the results in order.
    /// </summary>
    /// <typeparam name="TIn">The input element type.</typeparam>
    /// <typeparam name="TOut">The result type of each fetch.</typeparam>
    /// <param name="source">The source sequence.</param>
    /// <param name="f">The function that produces a fetch for each input element.</param>
    /// <returns>A fetch program that yields the collected results.</returns>
    public static Fetch<IReadOnlyList<TOut>> Traverse<TIn, TOut>(
        this IEnumerable<TIn> source,
        Func<TIn, Fetch<TOut>> f)
    {
        var list = source.ToList();
        return list.Select(f)
            .Aggregate(Done(ImmutableList<TOut>.Empty),
                (agg, curr) => agg.Zip(curr, (lst, r) => lst.Add(r)))
            .Map(lst => (IReadOnlyList<TOut>)lst);
    }
}

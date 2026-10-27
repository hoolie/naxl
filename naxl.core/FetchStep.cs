using System;

namespace Naxl.Core;

/// <summary>
/// Represents a single observation step of a fetch program.
/// A step is either completed or blocked on one or more requests.
/// </summary>
/// <typeparam name="Res">The result type of the step.</typeparam>
public abstract record FetchStep<Res>;

/// <summary>
/// A request-local continuation for a blocked fetch step.
/// </summary>
/// <typeparam name="Res">The eventual result type once the continuation finishes.</typeparam>
public sealed record BlockedRequest<Res>(
    IVar IVar,
    Continuation<Res> Continuation);

/// <summary>
/// A fetch step that cannot continue until one or more request-local continuations can resume.
/// </summary>
/// <typeparam name="Res">The eventual result type once a continuation finishes.</typeparam>
public sealed record Blocked<Res>(
    IReadOnlyList<BlockedRequest<Res>> Requests) : FetchStep<Res>;

/// <summary>
/// A completed fetch step.
/// </summary>
public sealed record Done<Res>(Res Value) : FetchStep<Res>;

/// <summary>
/// A fetch step that failed with an exception.
/// </summary>
public sealed record Throw<Res>(Exception Exception) : FetchStep<Res>;

public static class FetchStep
{
    /// <summary>
    /// Maps the completed value of a fetch step while preserving blocked structure.
    /// </summary>
    /// <typeparam name="A">The source result type.</typeparam>
    /// <typeparam name="B">The mapped result type.</typeparam>
    /// <param name="a">The source fetch step.</param>
    /// <param name="f">The mapping function.</param>
    /// <returns>The mapped fetch step.</returns>
    public static FetchStep<B> Map<A, B>(this FetchStep<A> a, Func<A, B> f) =>
        a switch
        {
            Blocked<A> blocked =>
                new Blocked<B>(blocked.Requests.Select(request => request.Map(step => step.Map(f))).ToArray()),
            Done<A>(var value) => new Done<B>(f(value)),
            Throw<A>(var exception) => new Throw<B>(exception),
            _ => throw new ArgumentOutOfRangeException(nameof(a))
        };

    /// <summary>
    /// Sequentially composes fetch steps.
    /// If the current step is blocked, the continuation remains deferred.
    /// </summary>
    /// <typeparam name="A">The source result type.</typeparam>
    /// <typeparam name="B">The result type of the bound step.</typeparam>
    /// <param name="a">The source fetch step.</param>
    /// <param name="f">The continuation to invoke after completion.</param>
    /// <returns>The composed step.</returns>
    public static FetchStep<B> Bind<A, B>(this FetchStep<A> a, Func<A, FetchStep<B>> f) =>
        a switch
        {
            Blocked<A>(var requests) =>
                new Blocked<B>(requests.Select(request => request.Map(step => step.Bind(f))).ToArray()),
            Done<A>(var value) => f(value),
            Throw<A>(var exception) => new Throw<B>(exception),
            _ => throw new ArgumentOutOfRangeException(nameof(a))
        };

    /// <summary>
    /// Recovers from a failed fetch step.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="step">The step to observe.</param>
    /// <param name="handler">The recovery continuation for a failure.</param>
    /// <returns>The recovered or original step.</returns>
    public static FetchStep<T> Catch<T>(this FetchStep<T> step, Func<Exception, FetchStep<T>> handler) =>
        step switch
        {
            Blocked<T>(var requests) =>
                new Blocked<T>(requests.Select(request => request.Map(next => next.Catch(handler))).ToArray()),
            Done<T> done => done,
            Throw<T>(var exception) => handler(exception),
            _ => throw new ArgumentOutOfRangeException(nameof(step))
        };

    /// <summary>
    /// Combines two fetch steps applicatively.
    /// When either side is blocked, the resulting step remains blocked until both sides can complete.
    /// </summary>
    /// <typeparam name="A">The result type of the first step.</typeparam>
    /// <typeparam name="B">The result type of the second step.</typeparam>
    /// <typeparam name="C">The combined result type.</typeparam>
    /// <param name="a">The first fetch step.</param>
    /// <param name="b">The second fetch step.</param>
    /// <param name="f">The function that combines both completed values.</param>
    /// <returns>The combined fetch step.</returns>
    public static FetchStep<C> Zip<A, B, C>(this FetchStep<A> a, FetchStep<B> b, Func<A, B, C> f) =>
        (a, b) switch
        {
            (Done<A>(var _a), Done<B>(var _b)) => new Done<C>(f(_a, _b)),
            (Throw<A>(var exception), Done<B>) => new Throw<C>(exception),
            (Done<A>, Throw<B>(var exception)) => new Throw<C>(exception),
            (Throw<A>(var exception), Throw<B>) => new Throw<C>(exception),
            (Throw<A>(var exception), Blocked<B>(var requests)) =>
                new Blocked<C>(
                    requests.Select(request => request.Map(step => step.Bind<B, C>(_ => new Throw<C>(exception)))).ToArray()),
            (Blocked<A>(var requests), Throw<B>(var exception)) =>
                new Blocked<C>(
                    requests.Select(request => request.Map(step => step.Bind<A, C>(_ => new Throw<C>(exception)))).ToArray()),
            (Blocked<A>(var requests), Done<B>(var _b)) =>
                new Blocked<C>(requests.Select(request => request.Map(step => step.Map(_a => f(_a, _b)))).ToArray()),
            (Done<A>(var _a), Blocked<B>(var requests)) =>
                new Blocked<C>(requests.Select(request => request.Map(step => step.Map(_b => f(_a, _b)))).ToArray()),
            (Blocked<A>(var requestsA), Blocked<B>(var requestsB)) =>
                new Blocked<C>(
                    requestsA.Select(request => request.Map(next => next.Zip(b, f)))
                        .Concat(
                            requestsB
                                .Where(requestB => requestsA.All(requestA => !ReferenceEquals(requestA.IVar, requestB.IVar)))
                                .Select(request => request.Map(next => a.Zip(next, f))))
                        .GroupBy(request => request.IVar)
                        .Select(group => group.First())
                        .ToArray()),
            _ => throw new ArgumentOutOfRangeException($"({nameof(a)},{nameof(b)}")
        };

    public static BlockedRequest<B> Map<A, B>(this BlockedRequest<A> request, Func<FetchStep<A>, FetchStep<B>> map) =>
        new(request.IVar, request.Continuation.Transform(map));
}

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

/// <summary>
/// A stale continuation resume that must be ignored by the scheduler.
/// </summary>
internal sealed record Stale<Res> : FetchStep<Res>;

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
            Stale<A> => new Stale<B>(),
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
            Stale<A> => new Stale<B>(),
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
            Stale<T> => new Stale<T>(),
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
        new ZipState<A, B, C>(a, b, f).Build();

    private sealed class ZipState<A, B, C>
    {
        private readonly Func<A, B, C> _f;
        private FetchStep<A> _left;
        private FetchStep<B> _right;
        private long _leftVersion;
        private long _rightVersion;

        public ZipState(FetchStep<A> left, FetchStep<B> right, Func<A, B, C> f)
        {
            _left = left;
            _right = right;
            _f = f;
        }

        public FetchStep<C> Build() =>
            (_left, _right) switch
            {
                (Stale<A>, _) or (_, Stale<B>) => new Stale<C>(),
                (Done<A> left, Done<B> right) => new Done<C>(_f(left.Value, right.Value)),
                (Throw<A> left, _) => new Throw<C>(left.Exception),
                (_, Throw<B> right) => new Throw<C>(right.Exception),
                (Blocked<A> left, Blocked<B> right) => BuildBlocked(left.Requests, right.Requests),
                (Blocked<A> left, Done<B>) => BuildBlocked(left.Requests, []),
                (Done<A>, Blocked<B> right) => BuildBlocked([], right.Requests),
                _ => throw new ArgumentOutOfRangeException($"({nameof(_left)},{nameof(_right)})")
            };

        public FetchStep<C> Resume(
            Continuation<A>? leftContinuation,
            long leftVersion,
            Continuation<B>? rightContinuation,
            long rightVersion)
        {
            var applied = false;
            if (leftContinuation is not null && leftVersion == _leftVersion)
            {
                _left = leftContinuation.Resume();
                _leftVersion++;
                applied = true;
            }

            if (rightContinuation is not null && rightVersion == _rightVersion)
            {
                _right = rightContinuation.Resume();
                _rightVersion++;
                applied = true;
            }

            return applied ? Build() : new Stale<C>();
        }

        private FetchStep<C> BuildBlocked(
            IReadOnlyList<BlockedRequest<A>> leftRequests,
            IReadOnlyList<BlockedRequest<B>> rightRequests)
        {
            var requests = new Dictionary<IVar, ZipRequest>();
            foreach (var request in leftRequests)
            {
                if (!requests.TryGetValue(request.IVar, out var entry))
                {
                    entry = new ZipRequest(request.IVar);
                    requests.Add(request.IVar, entry);
                }

                entry.Left ??= request.Continuation;
            }

            foreach (var request in rightRequests)
            {
                if (!requests.TryGetValue(request.IVar, out var entry))
                {
                    entry = new ZipRequest(request.IVar);
                    requests.Add(request.IVar, entry);
                }

                entry.Right ??= request.Continuation;
            }

            return new Blocked<C>(
                requests.Values
                    .Select(entry => new BlockedRequest<C>(
                        entry.IVar,
                        new ZipContinuation<A, B, C>(
                            this,
                            entry.Left,
                            _leftVersion,
                            entry.Right,
                            _rightVersion)))
                    .ToArray());
        }

        private sealed class ZipRequest(IVar ivar)
        {
            public IVar IVar { get; } = ivar;
            public Continuation<A>? Left { get; set; }
            public Continuation<B>? Right { get; set; }
        }
    }

    private sealed record ZipContinuation<A, B, C>(
        ZipState<A, B, C> State,
        Continuation<A>? Left,
        long LeftVersion,
        Continuation<B>? Right,
        long RightVersion) : Continuation<C>
    {
        public override FetchStep<C> Resume() =>
            State.Resume(Left, LeftVersion, Right, RightVersion);
    }

    public static BlockedRequest<B> Map<A, B>(this BlockedRequest<A> request, Func<FetchStep<A>, FetchStep<B>> map) =>
        new(request.IVar, request.Continuation.Transform(map));
}

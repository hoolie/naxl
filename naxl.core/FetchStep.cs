namespace Naxl.Core;

/// <summary>
/// Represents a single observation step of a fetch program.
/// A step is either completed or blocked on one or more requests.
/// </summary>
/// <typeparam name="Res">The result type of the step.</typeparam>
public abstract record FetchStep<Res>;

/// <summary>
/// A fetch step that cannot continue until the listed requests have been executed.
/// </summary>
/// <typeparam name="Res">The eventual result type once the continuation finishes.</typeparam>
/// <param name="Requests">The requests required to make progress.</param>
/// <param name="Continuation">The suspended remainder of the computation.</param>
public sealed record Blocked<Res>(
    IReadOnlyList<IRequest> Requests,
    Continuation<Res> Continuation) : FetchStep<Res>;

/// <summary>
/// A completed fetch step.
/// </summary>
/// <typeparam name="Res">The result type.</typeparam>
/// <param name="Value">The completed value.</param>
public sealed record Done<Res>(Res Value) : FetchStep<Res>;

/// <summary>
/// Extension methods for tasks, runtimes, fetch programs, sequences of inputs, and fetch steps.
/// </summary>
public static class FetchStep
{

    extension<A>(FetchStep<A> a)
    {
        /// <summary>
        /// Maps the completed value of a fetch step while preserving blocked structure.
        /// </summary>
        /// <typeparam name="B">The mapped result type.</typeparam>
        /// <param name="f">The mapping function.</param>
        /// <returns>The mapped fetch step.</returns>
        public FetchStep<B> Map<B>(Func<A, B> f) =>
            a switch
            {
                Blocked<A> blocked =>
                    new Blocked<B>(blocked.Requests, () => blocked.Continuation().Map(f)),
                Done<A>(var value) => new Done<B>(f(value)),
                _ => throw new ArgumentOutOfRangeException(nameof(a))
            };

        /// <summary>
        /// Sequentially composes fetch steps.
        /// If the current step is blocked, the continuation remains deferred.
        /// </summary>
        /// <typeparam name="B">The result type of the bound step.</typeparam>
        /// <param name="f">The continuation to invoke after completion.</param>
        /// <returns>The composed step.</returns>
        public FetchStep<B> Bind<B>(Func<A, FetchStep<B>> f) =>
            a switch
            {
                Blocked<A>(var reqs, var cont) =>
                    new Blocked<B>(
                        reqs,
                        () => cont().Bind(f)),
                Done<A>(var value) => f(value),
                _ => throw new ArgumentOutOfRangeException(nameof(a))
            };

        /// <summary>
        /// Combines two fetch steps applicatively.
        /// When either side is blocked, the resulting step remains blocked until both sides can complete.
        /// </summary>
        /// <typeparam name="B">The result type of the second step.</typeparam>
        /// <typeparam name="C">The combined result type.</typeparam>
        /// <param name="b">The second step.</param>
        /// <param name="f">The function that combines both completed values.</param>
        /// <returns>The combined fetch step.</returns>
        public FetchStep<C> Zip<B, C>(FetchStep<B> b, Func<A, B, C> f) =>
            (a, b) switch
            {
                (Done<A>(var _a), Done<B>(var _b)) => new Done<C>(f(_a, _b)),
                (Blocked<A>(var reqs, var cont), Done<B>(var _b)) =>
                    new Blocked<C>(
                        reqs,
                        () => cont().Map(_a => f(_a, _b))),

                (Done<A>(var _a), Blocked<B>(var reqs, var cont)) =>
                    new Blocked<C>(
                        reqs,
                        () => cont().Map(_b => f(_a, _b))),
                (Blocked<A>(var reqsA, var contA), Blocked<B>(var reqsB, var contB)) =>
                    new Blocked<C>(
                        reqsA.Concat(reqsB).ToArray(),
                        () => contA().Zip(contB(), f)
                    ),
                _ => throw new ArgumentOutOfRangeException($"({nameof(a)},{nameof(b)}")
            };
    }
}

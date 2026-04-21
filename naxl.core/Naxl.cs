using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Naxl.Core;

/// <summary>
/// Marks methods or declarations that are intended to be processed by the Naxl optimization pipeline.
/// </summary>
public class OptimizeAttribute : Attribute;

/// <summary>
/// Entry points for authoring Naxl programs.
/// </summary>
public static class Naxl
{
    /// <summary>
    /// Evaluates the supplied thunk and returns the resulting fetch program.
    /// This method exists as a stable marker for optimized query-syntax code.
    /// </summary>
    /// <typeparam name="T">The final result type produced by the fetch program.</typeparam>
    /// <param name="expr">A thunk that builds the fetch program.</param>
    /// <returns>The fetch program returned by <paramref name="expr"/>.</returns>
    public static Fetch<T> Do<T>(Func<Fetch<T>> expr) => expr();
}

/// <summary>
/// Mutable runtime store used while executing a fetch program.
/// It acts as the request result cache shared across evaluation rounds.
/// </summary>
public interface IRuntime
{
    /// <summary>
    /// Stores the resolved value for a request.
    /// </summary>
    /// <param name="key">The request that was resolved.</param>
    /// <param name="value">The resolved response value.</param>
    void Add(IRequest key, object value);

    /// <summary>
    /// Attempts to retrieve a previously stored result for a request.
    /// </summary>
    /// <param name="key">The request to look up.</param>
    /// <returns>
    /// A populated option when the request has already been resolved; otherwise an empty option.
    /// </returns>
    Option<object> TryGetResult(IRequest key);
}

/// <summary>
/// Default in-memory implementation of <see cref="IRuntime"/>.
/// </summary>
public class Runtime : IRuntime
{
    private readonly Dictionary<IRequest, object> _dict = new();

    /// <inheritdoc />
    public void Add(IRequest key, object value) => _dict.Add(key, value);

    /// <inheritdoc />
    public Option<object> TryGetResult(IRequest key) =>
        _dict.TryGetValue(key, out var value)
            ? new Some<object>(value)
            : new None<object>();
}

/// <summary>
/// Typed request marker interface.
/// </summary>
/// <typeparam name="TResponse">The response type produced when the request is executed.</typeparam>
public interface IRequest<out TResponse> : IRequest
{
}

/// <summary>
/// Untyped request marker interface used for runtime bookkeeping and batching.
/// </summary>
public interface IRequest
{
}

/// <summary>
/// Represents the suspended remainder of a blocked fetch computation.
/// </summary>
/// <typeparam name="A">The result type of the resumed computation.</typeparam>
/// <returns>The next fetch step after resuming.</returns>
public delegate FetchStep<A> Continuation<A>();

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
/// Represents a fetch program that observes the current runtime and yields the next execution step.
/// </summary>
/// <typeparam name="Res">The final result type of the program.</typeparam>
/// <param name="runtime">The shared runtime cache for the current execution.</param>
/// <returns>The next step of the program.</returns>
public delegate FetchStep<Res> Fetch<Res>(IRuntime runtime);

/// <summary>
/// Constructors for primitive fetch programs.
/// </summary>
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
        runtime => runtime.TryGetResult<T>(req) switch
        {
            Some<T> some => new Done<T>(some.Value),
            None<T> => new Blocked<T>(
                [req],
                () => runtime.TryGetResult<T>(req) switch
                {
                    Some<T> some => new Done<T>(
                        some.Value),
                    _ => throw new ArgumentOutOfRangeException()
                }),

            _ => throw new ArgumentOutOfRangeException()
        };

    /// <summary>
    /// Lifts a pure value into a completed fetch program.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="val">The value to wrap.</param>
    /// <returns>A fetch program that is already complete.</returns>
    public static Fetch<T> Done<T>(T val) => runtime => new Done<T>(val);
}

/// <summary>
/// Extension methods for tasks, runtimes, fetch programs, sequences of inputs, and fetch steps.
/// </summary>
public static class FetchExt
{
    extension<T>(Task<T> t)
    {
        /// <summary>
        /// Awaits the task and applies a continuation that does not produce a value.
        /// </summary>
        /// <param name="f">The continuation to invoke with the task result.</param>
        /// <returns>A task that completes after the continuation has run.</returns>
        public async Task Then(Action<T> f) => f(await t);

        /// <summary>
        /// Awaits the task and maps its result.
        /// </summary>
        /// <typeparam name="R">The mapped result type.</typeparam>
        /// <param name="f">The mapping function.</param>
        /// <returns>A task that completes with the mapped result.</returns>
        public async Task<R> Then<R>(Func<T, R> f) => f(await t);

        /// <summary>
        /// Awaits the task and binds it to another asynchronous computation.
        /// </summary>
        /// <typeparam name="R">The result type of the bound task.</typeparam>
        /// <param name="f">The continuation producing the next task.</param>
        /// <returns>The task produced by <paramref name="f"/>.</returns>
        public async Task<R> Bind<R>(Func<T, Task<R>> f) => await f(await t);
    }

    extension(IRuntime runtime)
    {
        /// <summary>
        /// Attempts to retrieve a cached request result and cast it to the requested type.
        /// </summary>
        /// <typeparam name="T">The expected response type.</typeparam>
        /// <param name="req">The request to resolve.</param>
        /// <returns>A populated option when a cached value exists; otherwise an empty option.</returns>
        public Option<T> TryGetResult<T>(IRequest req) => runtime.TryGetResult(req).Map(resp => (T)resp);
    }

    extension<A>(Fetch<A> a)
    {
        /// <summary>
        /// Maps the final result of a fetch program.
        /// </summary>
        /// <typeparam name="B">The mapped result type.</typeparam>
        /// <param name="f">The mapping function.</param>
        /// <returns>A fetch program producing the mapped result.</returns>
        public Fetch<B> Map<B>(Func<A, B> f) => runtime => a(runtime).Map(f);

        /// <summary>
        /// Sequentially composes two fetch programs.
        /// </summary>
        /// <typeparam name="B">The result type of the bound computation.</typeparam>
        /// <param name="f">The continuation that builds the next fetch program from the first result.</param>
        /// <returns>A composed fetch program.</returns>
        public Fetch<B> Bind<B>(Func<A, Fetch<B>> f) => runtime => a(runtime).Bind(step => f(step)(runtime));

        /// <summary>
        /// Combines two fetch programs applicatively.
        /// Both programs are inspected against the same runtime so blocked requests can accumulate.
        /// </summary>
        /// <typeparam name="B">The result type of the second fetch.</typeparam>
        /// <typeparam name="C">The combined result type.</typeparam>
        /// <param name="b">The second fetch program.</param>
        /// <param name="f">The function that combines both results.</param>
        /// <returns>A fetch program producing the combined result.</returns>
        public Fetch<C> Zip<B, C>(Fetch<B> b, Func<A, B, C> f) => runtime => a(runtime).Zip(b(runtime), f);

        /// <summary>
        /// LINQ query syntax alias for <see cref="Map{A,B}(Fetch{A}, Func{A, B})"/>.
        /// </summary>
        /// <typeparam name="B">The mapped result type.</typeparam>
        /// <param name="f">The projection function.</param>
        /// <returns>A fetch program producing the projected result.</returns>
        public Fetch<B> Select<B>(Func<A, B> f) => runtime => a(runtime).Map(f);

        /// <summary>
        /// LINQ query syntax alias for monadic composition.
        /// </summary>
        /// <typeparam name="B">The intermediate result type.</typeparam>
        /// <typeparam name="C">The final projected result type.</typeparam>
        /// <param name="bind">The binder that produces the next fetch program.</param>
        /// <param name="merge">The projection that combines the outer and inner results.</param>
        /// <returns>A composed fetch program suitable for LINQ query syntax.</returns>
        public Fetch<C> SelectMany<B, C>(Func<A, Fetch<B>> bind, Func<A, B, C> merge) =>
            a.Bind(_a => bind(_a).Map(_b => merge(_a, _b)));
    }


    extension<TIn>(IEnumerable<TIn> source)

    {
        /// <summary>
        /// Traverses the source sequence, applies a fetch-producing function to each element,
        /// and accumulates the results in order.
        /// </summary>
        /// <typeparam name="TOut">The result type of each fetch.</typeparam>
        /// <param name="f">The function that produces a fetch for each input element.</param>
        /// <returns>A fetch program that yields the collected results.</returns>
        public Fetch<IReadOnlyList<TOut>> Traverse<TOut>(
            Func<TIn, Fetch<TOut>> f)
            => source.Select(f)
                .Aggregate(Fetch.Done(ImmutableList<TOut>.Empty),
                    (agg, curr) => agg.Zip(curr, (lst, r) => lst.Add(r)))
                .Map(lst => (IReadOnlyList<TOut>)lst);
    }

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

/// <summary>
/// Executes a collected request batch and stores the resulting values in the runtime.
/// </summary>
public interface IRequestBatchHandler
{
    /// <summary>
    /// Executes the supplied requests and writes the resulting values into <paramref name="runtime"/>.
    /// </summary>
    /// <param name="requests">The batch of pending requests.</param>
    /// <param name="runtime">The runtime cache that should receive the results.</param>
    /// <param name="cancellationToken">A token used to cancel batch execution.</param>
    /// <returns>A task that completes when the batch has been executed.</returns>
    Task ExecuteBatchAsync(
        IReadOnlyList<IRequest> requests,
        IRuntime runtime,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Evaluates fetch programs by repeatedly executing blocked request batches until a final value is produced.
/// </summary>
public static class Runner
{
    /// <summary>
    /// Executes a fetch program using a batch handler.
    /// </summary>
    /// <typeparam name="Res">The final result type of the program.</typeparam>
    /// <param name="program">The fetch program to execute.</param>
    /// <param name="handler">The batch handler responsible for fulfilling blocked requests.</param>
    /// <param name="cancellationToken">A token used to cancel execution.</param>
    /// <returns>The final program result.</returns>
    public static async Task<Res> Execute<Res>(
        Fetch<Res> program,
        IRequestBatchHandler handler,
        CancellationToken cancellationToken = default)

    {
        var runtime = new Runtime();
        var step = program(runtime);
        while (true)
            switch (step)
            {
                case Done<Res>(var value):
                    return value;

                case Blocked<Res>(var requests, var continuation):


                    var missingRequests =
                        requests.Distinct()
                            .Where(req => runtime.TryGetResult(req) is None<object>)
                            .ToArray();
                    await handler.ExecuteBatchAsync(missingRequests, runtime, cancellationToken);

                    step = continuation();
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(step));
            }
    }

    /// <summary>
    /// Executes a homogeneous fetch program using a simple request function for one request type.
    /// </summary>
    /// <typeparam name="Res">The final result type of the program.</typeparam>
    /// <typeparam name="T">The response type returned by the request function.</typeparam>
    /// <param name="program">The fetch program to execute.</param>
    /// <param name="fetch">The function used to resolve individual requests.</param>
    /// <returns>The final program result.</returns>
    public static async Task<Res> Execute<Res, T>(
        Fetch<Res> program,
        Func<IRequest<T>, Task<T>> fetch)
    {
        var runtime = new Runtime();
        var step = program(runtime);
        while (true)
            switch (step)
            {
                case Done<Res>(var value):
                    return value;

                case Blocked<Res>(var requests, var continuation):


                    var results =
                        requests.Where(req => runtime.TryGetResult(req) is None<T>)
                            .Select(req => fetch((IRequest<T>)req).Then(resp => runtime.Add(req, resp)));
                    await Task.WhenAll(results);

                    step = continuation();
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(step));
            }
    }
}

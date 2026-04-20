using System.Collections.Immutable;

namespace Naxl.Core;

public class OptimizeAttribute : Attribute;

public static class Naxl
{
    public static Fetch<T> Do<T>(Func<Fetch<T>> expr) => expr();
}

public interface IRuntime
{
    void Add(IRequest key, object value);
    Option<object> TryGetResult(IRequest key);
}

public class Runtime : IRuntime
{
    private readonly Dictionary<IRequest, object> _dict = new();

    public void Add(IRequest key, object value) => _dict.Add(key, value);

    public Option<object> TryGetResult(IRequest key) =>
        _dict.TryGetValue(key, out var value)
            ? new Some<object>(value)
            : new None<object>();
}

public interface IRequest<out TResponse> : IRequest
{
}

public interface IRequest
{
}

public delegate FetchStep<A> Continuation<A>();

public abstract record FetchStep<Res>;

public sealed record Blocked<Res>(
    IReadOnlyList<IRequest> Requests,
    Continuation<Res> Continuation) : FetchStep<Res>;

public sealed record Done<Res>(Res Value) : FetchStep<Res>;

public delegate FetchStep<Res> Fetch<Res>(Runtime runtime);

// public sealed record Blocked<Req, Res>(Req Request, Action<Res> Continuation);
// public sealed record Done<Req, Res>(Res Value);
// public union FetchStep<Req,Res>(Blocked<Req,Res>, Done<Req,Res>);
public static class Fetch
{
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

    public static Fetch<T> Done<T>(T val) => runtime => new Done<T>(val);
}

public static class FetchExt
{
    extension<T>(Task<T> t)
    {
        public async Task Then(Action<T> f) => f(await t);
        public async Task<R> Then<R>(Func<T, R> f) => f(await t);
        public async Task<R> Bind<R>(Func<T, Task<R>> f) => await f(await t);
    }

    extension(IRuntime runtime)
    {
        public Option<T> TryGetResult<T>(IRequest req) => runtime.TryGetResult(req).Map(resp => (T)resp);
    }

    extension<A>(Fetch<A> a)
    {
        public Fetch<B> Map<B>(Func<A, B> f) => runtime => a(runtime).Map(f);
        public Fetch<B> Bind<B>(Func<A, Fetch<B>> f) => runtime => a(runtime).Bind(step => f(step)(runtime));
        public Fetch<C> Zip<B, C>(Fetch<B> b, Func<A, B, C> f) => runtime => a(runtime).Zip(b(runtime), f);

        public Fetch<B> Select<B>(Func<A, B> f) => runtime => a(runtime).Map(f);

        public Fetch<C> SelectMany<B, C>(Func<A, Fetch<B>> bind, Func<A, B, C> merge) =>
            a.Bind(_a => bind(_a).Map(_b => merge(_a, _b)));
    }


    extension<TIn>(IEnumerable<TIn> source)

    {
        public Fetch<IReadOnlyList<TOut>> Traverse<TOut>(
            Func<TIn, Fetch<TOut>> f)
            => source.Select(f)
                .Aggregate(Fetch.Done(ImmutableList<TOut>.Empty),
                    (agg, curr) => agg.Zip(curr, (lst, r) => lst.Add(r)))
                .Map(lst => (IReadOnlyList<TOut>)lst);
    }

    extension<A>(FetchStep<A> a)
    {
        public FetchStep<B> Map<B>(Func<A, B> f) =>
            a switch
            {
                Blocked<A> blocked =>
                    new Blocked<B>(blocked.Requests, () => blocked.Continuation().Map(f)),
                Done<A>(var value) => new Done<B>(f(value)),
                _ => throw new ArgumentOutOfRangeException(nameof(a))
            };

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

    // public static Task<Res> Execute<Req, Res>(FetchStep<Req, Res> step, Fetch<Req, Res> fetch) =>
    //     step switch
    //     {
    //         Done<Req, Res> done => Task.FromResult(done.Value),
    //         Blocked<Req, Res> blocked => fetch(blocked.Requests)
    //             .Then(blocked.Continuation)
    //             .Bind(res => Execute(res, fetch)),
    //         _ => throw new ArgumentOutOfRangeException(nameof(step), step, null)
    //     };
}

public interface IRequestBatchHandler
{
    Task ExecuteBatchAsync(
        IReadOnlyList<IRequest> requests,
        IRuntime runtime,
        CancellationToken cancellationToken = default);
}

public static class Runner
{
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
namespace naxl.core;

using Store = Dictionary<object, object> ;
    
public abstract record Result<TSuccess, TFailure>;
public record Success<TSuccess, TFailure>(TSuccess Value): Result<TSuccess, TFailure>;

public record Failure<TSuccess, TFailure>(TFailure Error): Result<TSuccess, TFailure>;
    
public static class Fetch
{
    public static FetchStep<Req, ReqRes, ReqRes> Request<Req, ReqRes>(Req req) =>
        new Blocked<Req, ReqRes, ReqRes>(
            new[] { req },
            results => new Done<Req, ReqRes, ReqRes>(results[0]));
}

public delegate FetchStep<Req, ReqRes, A> Continuation<Req, ReqRes, A>(IReadOnlyList<ReqRes> res);
public abstract record FetchStep<Req, ReqRes, Res>;

public sealed record Blocked<Req, ReqRes, Res>(
    IReadOnlyList<Req> Requests,
    Continuation<Req,ReqRes,Res> Continuation) : FetchStep<Req, ReqRes, Res>;

public sealed record Done<Req, ReqRes, Res>(Res Value) : FetchStep<Req, ReqRes, Res>;
public delegate FetchStep<Req, ReqRes, Res> Fetch<Req, ReqRes, Res>();
// public sealed record Blocked<Req, Res>(Req Request, Action<Res> Continuation);
// public sealed record Done<Req, Res>(Res Value);
// public union FetchStep<Req,Res>(Blocked<Req,Res>, Done<Req,Res>);

public static class FetchExt
{
    extension<T>(Task<T> t)
    {
        public async Task<R> Then<R>(Func<T, R> f) => f(await t);
        public async Task<R> Bind<R>(Func<T, Task<R>> f) => await f(await t);
    }

    extension<Req, ReqRes, A>(FetchStep<Req, ReqRes, A> a)
    {
        public FetchStep<Req, ReqRes, B> Map<B>(Func<A, B> f) =>
            a switch {
                Blocked<Req, ReqRes, A> blocked =>
                    new Blocked<Req, ReqRes, B>(blocked.Requests, res => blocked.Continuation(res).Map(f)),
                Done<Req, ReqRes, A>(var value) => new Done<Req,ReqRes,B>(f(value)),
                _ => throw new ArgumentOutOfRangeException(nameof(a))
            };
        public FetchStep<Req, ReqRes, B> Bind<B>(Func<A, FetchStep<Req, ReqRes, B>> f) =>
            a switch
            {
                Blocked<Req, ReqRes, A>(var reqs, var cont) =>
                    new Blocked<Req, ReqRes, B>(
                        reqs,
                        res => cont(res).Bind(f)),
                Done<Req, ReqRes, A>(var value) => f(value),
                _ => throw new ArgumentOutOfRangeException(nameof(a))
            };

        public FetchStep<Req, ReqRes, C> Zip<B, C>(FetchStep<Req, ReqRes, B> b, Func<A, B, C> f) =>
            (a, b) switch {
                (Done<Req, ReqRes, A>(var _a), Done<Req, ReqRes, B>(var _b)) => new Done<Req, ReqRes, C>( f(_a,_b)),
                (Blocked<Req, ReqRes, A>(var reqs, var cont), Done<Req, ReqRes, B>(var _b)) =>
                    new Blocked <Req, ReqRes, C>(
                        reqs,
                        (res)=> cont(res).Map( _a => f(_a,_b))),
                
                (Done<Req, ReqRes, A>(var _a), Blocked<Req, ReqRes, B>(var reqs, var cont)) =>
                    new Blocked <Req, ReqRes, C>(
                        reqs,
                        (res)=> cont(res).Map( _b => f(_a,_b))),
                (Blocked<Req, ReqRes, A>(var reqsA, var contA),Blocked<Req, ReqRes, B>(var reqsB, var contB)) => 
                    new Blocked<Req, ReqRes, C>(
                            reqsA.Concat(reqsB).ToArray(),
                            res => contA(res.Take(reqsA.Count).ToArray()).Zip(contB(res.Skip(reqsA.Count).ToArray()),f)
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
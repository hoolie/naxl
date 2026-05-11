namespace Naxl.Core;

/// <summary>
/// Represents the suspended remainder of a blocked fetch computation.
/// </summary>
/// <typeparam name="A">The result type of the resumed computation.</typeparam>
public abstract record Continuation<A>
{
    public abstract FetchStep<A> Resume();
}

public sealed record ThunkContinuation<A>(Func<FetchStep<A>> Next) : Continuation<A>
{
    public override FetchStep<A> Resume() => Next();
}

public sealed record TransformContinuation<A, B>(
    Continuation<A> Inner,
    Func<FetchStep<A>, FetchStep<B>> Transform) : Continuation<B>
{
    public override FetchStep<B> Resume() => Transform(Inner.Resume());
}

public static class Continuation
{
    public static Continuation<A> Suspend<A>(Func<FetchStep<A>> next) => new ThunkContinuation<A>(next);

    public static Continuation<B> Transform<A, B>(
        this Continuation<A> continuation,
        Func<FetchStep<A>, FetchStep<B>> transform) =>
        new TransformContinuation<A, B>(continuation, transform);
}

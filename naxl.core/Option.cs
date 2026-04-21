using System;

namespace Naxl.Core;

public abstract record Option<T>
{
};

public static class Option
{
    public static Option<T> None<T>() => new None<T>();
    public static Option<T> Some<T>(T value) => new Some<T>(value);
    extension<A>(Option<A> a)
    {
        public Option<B> Map<B>(Func<A, B> f) => a switch
        {
            None<A> => None<B>(),
            Some<A> some => Some(f(some.Value)),
            _ => throw new ArgumentOutOfRangeException(nameof(a))
        };
        public A Match(Func<A> whenNone) => a switch
        {
            Some<A> some => some.Value,
            None<A> => whenNone(),
            _ => throw new ArgumentOutOfRangeException(nameof(a))
        };
    }
}

public record Some<T>(T Value) : Option<T>;
public record None<T> : Option<T>;

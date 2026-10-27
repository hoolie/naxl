using System;

namespace Naxl.Core.Utils;

public abstract record Option<T>;

public static class Option
{
    public static Option<T> None<T>() => new None<T>();
    public static Option<T> Some<T>(T value) => new Some<T>(value);

    /// <summary>
    /// Transforms the value inside an option if it is Some, or returns None if it is None.
    /// </summary>
    public static Option<B> Map<A, B>(this Option<A> a, Func<A, B> f) => a switch
    {
        None<A> => None<B>(),
        Some<A> some => Some(f(some.Value)),
            _ => throw new ArgumentOutOfRangeException(nameof(a))
        };

    /// <summary>
    /// Returns the value if Some, or computes a fallback value if None.
    /// </summary>
    public static A Match<A>(this Option<A> a, Func<A> whenNone) => a switch
    {
        Some<A> some => some.Value,
        None<A> => whenNone(),
        _ => throw new ArgumentOutOfRangeException(nameof(a))
    };
}

public record Some<T>(T Value) : Option<T>;
public record None<T> : Option<T>;

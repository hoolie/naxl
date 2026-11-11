namespace Naxl.Core;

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
    public static Func<Fetch<T>> Do<T>(Func<Fetch<T>> expr) => expr;

    public static Fetch<TOut> Do<T1, TOut>(T1 arg1, Func<T1, Fetch<TOut>> expr) => expr(arg1);

    public static TResult Do<T1, TResult>(T1 arg1, Func<T1, TResult> expr) => expr(arg1);

    public static Fetch<TOut> Do<T1, T2, TOut>(T1 arg1, T2 arg2, Func<T1, T2, Fetch<TOut>> expr) => expr(arg1, arg2);

    public static TResult Do<T1, T2, TResult>(T1 arg1, T2 arg2, Func<T1, T2, TResult> expr) => expr(arg1, arg2);

    public static Fetch<TOut> Do<T1, T2, T3, TOut>(T1 arg1, T2 arg2, T3 arg3, Func<T1, T2, T3, Fetch<TOut>> expr) => expr(arg1, arg2, arg3);

    public static TResult Do<T1, T2, T3, TResult>(T1 arg1, T2 arg2, T3 arg3, Func<T1, T2, T3, TResult> expr) => expr(arg1, arg2, arg3);

    public static Fetch<TOut> Do<T1, T2, T3, T4, TOut>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, Func<T1, T2, T3, T4, Fetch<TOut>> expr) => expr(arg1, arg2, arg3, arg4);

    public static TResult Do<T1, T2, T3, T4, TResult>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, Func<T1, T2, T3, T4, TResult> expr) => expr(arg1, arg2, arg3, arg4);

    public static Fetch<TOut> Do<T1, T2, T3, T4, T5, TOut>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, Func<T1, T2, T3, T4, T5, Fetch<TOut>> expr) => expr(arg1, arg2, arg3, arg4, arg5);

    public static TResult Do<T1, T2, T3, T4, T5, TResult>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, Func<T1, T2, T3, T4, T5, TResult> expr) => expr(arg1, arg2, arg3, arg4, arg5);

    public static Fetch<TOut> Do<T1, T2, T3, T4, T5, T6, TOut>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, Func<T1, T2, T3, T4, T5, T6, Fetch<TOut>> expr) => expr(arg1, arg2, arg3, arg4, arg5, arg6);

    public static TResult Do<T1, T2, T3, T4, T5, T6, TResult>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, Func<T1, T2, T3, T4, T5, T6, TResult> expr) => expr(arg1, arg2, arg3, arg4, arg5, arg6);

    public static Fetch<TOut> Do<T1, T2, T3, T4, T5, T6, T7, TOut>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, Func<T1, T2, T3, T4, T5, T6, T7, Fetch<TOut>> expr) => expr(arg1, arg2, arg3, arg4, arg5, arg6, arg7);

    public static TResult Do<T1, T2, T3, T4, T5, T6, T7, TResult>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, Func<T1, T2, T3, T4, T5, T6, T7, TResult> expr) => expr(arg1, arg2, arg3, arg4, arg5, arg6, arg7);

    public static Fetch<TOut> Do<T1, T2, T3, T4, T5, T6, T7, T8, TOut>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, Func<T1, T2, T3, T4, T5, T6, T7, T8, Fetch<TOut>> expr) => expr(arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8);

    public static TResult Do<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, Func<T1, T2, T3, T4, T5, T6, T7, T8, TResult> expr) => expr(arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8);

    public static Fetch<TOut> Do<T1, T2, T3, T4, T5, T6, T7, T8, T9, TOut>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, T9 arg9, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, Fetch<TOut>> expr) => expr(arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9);

    public static TResult Do<T1, T2, T3, T4, T5, T6, T7, T8, T9, TResult>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, T9 arg9, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, TResult> expr) => expr(arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9);

    public static Fetch<TOut> Do<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, TOut>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, T9 arg9, T10 arg10, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, Fetch<TOut>> expr) => expr(arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10);

    public static TResult Do<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, TResult>(T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7, T8 arg8, T9 arg9, T10 arg10, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, TResult> expr) => expr(arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10);
}

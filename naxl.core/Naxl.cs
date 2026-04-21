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
    public static Func<Fetch<T>> Do<T>(Func<Fetch<T>> expr) => expr;
    public static Fetch<TOut> Do<T1,TOut>(T1 arg1,Func<T1,Fetch<TOut>> expr) => expr(arg1);
}
namespace Naxl.Core;

public static class TaskExtensions
{
    /// <summary>
    /// Awaits the task and applies a continuation that does not produce a value.
    /// </summary>
    /// <typeparam name="T">The task result type.</typeparam>
    /// <param name="t">The task to await.</param>
    /// <param name="f">The continuation to invoke with the task result.</param>
    /// <returns>A task that completes after the continuation has run.</returns>
    public static async Task Then<T>(this Task<T> t, Action<T> f) => f(await t);

    /// <summary>
    /// Awaits the task and maps its result.
    /// </summary>
    /// <typeparam name="T">The task result type.</typeparam>
    /// <typeparam name="R">The mapped result type.</typeparam>
    /// <param name="t">The task to await.</param>
    /// <param name="f">The mapping function.</param>
    /// <returns>A task that completes with the mapped result.</returns>
    public static async Task<R> Then<T, R>(this Task<T> t, Func<T, R> f) => f(await t);

    /// <summary>
    /// Awaits the task and binds it to another asynchronous computation.
    /// </summary>
    /// <typeparam name="T">The task result type.</typeparam>
    /// <typeparam name="R">The result type of the bound task.</typeparam>
    /// <param name="t">The task to await.</param>
    /// <param name="f">The continuation producing the next task.</param>
    /// <returns>The task produced by <paramref name="f"/>.</returns>
    public static async Task<R> Bind<T, R>(this Task<T> t, Func<T, Task<R>> f) => await f(await t);
}

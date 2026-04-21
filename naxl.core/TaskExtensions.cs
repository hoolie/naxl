namespace Naxl.Core;

public static class TaskExtensions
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
}
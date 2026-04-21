namespace Naxl.Core;

public static class Runtime
{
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
}
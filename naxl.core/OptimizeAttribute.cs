namespace Naxl.Core;

/// <summary>
///     Marks a static method whose expression body is a Naxl query expression for
///     applicative optimization. The generator emits an optimized <c>_Optimized</c>
///     variant and intercepts every in-compilation call site to route through it.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class OptimizeAttribute : Attribute
{
}

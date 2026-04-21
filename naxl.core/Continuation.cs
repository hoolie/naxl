namespace Naxl.Core;

/// <summary>
/// Represents the suspended remainder of a blocked fetch computation.
/// </summary>
/// <typeparam name="A">The result type of the resumed computation.</typeparam>
/// <returns>The next fetch step after resuming.</returns>
public delegate FetchStep<A> Continuation<A>();
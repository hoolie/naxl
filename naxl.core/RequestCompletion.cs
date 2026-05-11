using System;

namespace Naxl.Core;

/// <summary>
/// A typed request completion published by a data source back to the scheduler.
/// </summary>
public abstract record RequestCompletion(IVar IVar)
{
    public IRequest Request => IVar.Request;
}

public sealed record RequestSucceeded(IVar IVar, object? Value) : RequestCompletion(IVar);

public sealed record RequestFailed(IVar IVar, Exception Exception) : RequestCompletion(IVar);

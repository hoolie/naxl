using System;

namespace Naxl.Core;

public abstract record RequestResult;

public sealed record RequestSuccess(object? Value) : RequestResult;

public sealed record RequestFailure(Exception Exception) : RequestResult;

public abstract record RequestResult<T>;

public sealed record RequestSuccess<T>(T Value) : RequestResult<T>;

public sealed record RequestFailure<T>(Exception Exception) : RequestResult<T>;

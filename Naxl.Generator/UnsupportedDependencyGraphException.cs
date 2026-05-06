using System;

namespace Naxl.Generator;

internal sealed class UnsupportedDependencyGraphException(string message) : InvalidOperationException(message);

using System;
using Microsoft.CodeAnalysis;

namespace Naxl.Generator;

internal static class GeneratorExceptionDiagnostics
{
    public static Diagnostic Create(Exception exception, Location location) =>
        exception switch
        {
            UnsupportedDependencyGraphException unsupported => Diagnostic.Create(
                GeneratorDiagnostics.UnsupportedDependencyGraph,
                location,
                unsupported.Message),
            _ => Diagnostic.Create(
                GeneratorDiagnostics.GenerationFailed,
                location,
                exception.Message)
        };
}

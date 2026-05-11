using Microsoft.CodeAnalysis;

namespace Naxl.Generator;

internal sealed record GenerationError(DiagnosticDescriptor Descriptor, string Message)
{
    public Location? Location { get; init; }

    public Diagnostic ToDiagnostic(Location? fallbackLocation = null) =>
        Diagnostic.Create(Descriptor, Location ?? fallbackLocation, Message);
}

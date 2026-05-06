using Microsoft.CodeAnalysis;

namespace Naxl.Generator;

internal sealed record GenerationError(DiagnosticDescriptor Descriptor, string Message)
{
    public Diagnostic ToDiagnostic(Location location) => Diagnostic.Create(Descriptor, location, Message);
}

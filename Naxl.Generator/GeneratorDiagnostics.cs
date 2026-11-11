using Microsoft.CodeAnalysis;

namespace Naxl.Generator;

internal static class GeneratorDiagnostics
{
    public static readonly DiagnosticDescriptor InvalidInvocationData = new(
        id: "NAXL001",
        title: "Invalid Naxl.Do invocation",
        messageFormat: "{0}",
        category: "Naxl.Generator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor GenerationFailed = new(
        id: "NAXL002",
        title: "Failed to generate optimized Naxl.Do method",
        messageFormat: "{0}",
        category: "Naxl.Generator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnsupportedDependencyGraph = new(
        id: "NAXL003",
        title: "Unsupported Naxl.Do dependency graph",
        messageFormat: "{0}",
        category: "Naxl.Generator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InvalidOptimizeTarget = new(
        id: "NAXL004",
        title: "Invalid [Naxl.Core.Optimize] target",
        messageFormat: "{0}",
        category: "Naxl.Generator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);
}

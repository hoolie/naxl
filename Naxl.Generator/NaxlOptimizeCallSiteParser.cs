using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

internal sealed record NaxlOptimizeCallSite(string Key, InterceptableLocation Location);

internal static class NaxlOptimizeCallSiteParser
{
    public static bool IsCandidate(SyntaxNode node) => node is InvocationExpressionSyntax;

    public static NaxlOptimizeCallSite? TryParse(GeneratorSyntaxContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;

        var name = GetSimpleName(invocation.Expression);
        if (name is null)
            return null;

        if (!NaxlOptimizeMetadata.GetAnnotatedMethodNames(context.SemanticModel.Compilation).Contains(name))
            return null;

        if (context.SemanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
            return null;

        if (!NaxlOptimizeMetadata.ShouldRedirectCall(method))
            return null;

        var location = context.SemanticModel.GetInterceptableLocation(invocation);
        if (location is null)
            return null;

        return new NaxlOptimizeCallSite(NaxlOptimizeMethodParser.GetKey(method), location);
    }

    private static string? GetSimpleName(ExpressionSyntax expression) => expression switch
    {
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax memberBinding => memberBinding.Name.Identifier.ValueText,
        GenericNameSyntax generic => generic.Identifier.ValueText,
        _ => null
    };
}

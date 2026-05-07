using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

internal static class NaxlDoParser
{
    public static NaxlDoInvocationModel? TryParse(GeneratorSyntaxContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;

        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            return null;

        if (memberAccess.Name.Identifier.Text != "Do")
            return null;

        if (!IsNaxlDoMethod(memberAccess))
            return null;
        // todo: starting from here we can validate

        var args = invocation.ArgumentList.Arguments;
        if (args.Count == 0)
            return null;

        LambdaExpressionSyntax? lambdaArg = null;
        if (args.Count == 1)
        {
            lambdaArg = args[0].Expression as LambdaExpressionSyntax;
        }
        else if (args.Count == 2)
        {
            lambdaArg = args[1].Expression as LambdaExpressionSyntax;
        }

        if (lambdaArg is null)
            return null;

        var lambdaBody = lambdaArg.Body;
        if (lambdaBody is not QueryExpressionSyntax queryExpr)
            return null;

        var parsedQuery = QuerySyntaxClauses.FromQueryExpressionSyntax(queryExpr);
        if (parsedQuery is null)
            return null;

        var dependencies = ClauseDependencies.FromQuerySyntaxClauses(parsedQuery, context.SemanticModel);
        var doSymbol = context.SemanticModel.GetSymbolInfo(memberAccess).Symbol as IMethodSymbol;
        if (doSymbol is null)
            return null;

        var containingType = GetContainingType(invocation, context.SemanticModel);
        var location = context.SemanticModel.GetInterceptableLocation(invocation);

        return new NaxlDoInvocationModel(
            Invocation: invocation,
            Lambda: lambdaArg,
            Dependencies: dependencies switch
            {
                Success<ImmutableList<ClauseDependencyModel>, ImmutableList<GenerationError>> success => success.Value.ToArray(),
                _ => []
            },
            ParseErrors: dependencies switch
            {
                Success<ImmutableList<ClauseDependencyModel>, ImmutableList<GenerationError>> => [],
                Failure<ImmutableList<ClauseDependencyModel>, ImmutableList<GenerationError>> failure => failure.Error,
                _ => []
            },
            ContainingType: containingType,
            InterceptableLocation: location,
            SemanticModel: context.SemanticModel);
    }

    private static bool IsNaxlDoMethod(MemberAccessExpressionSyntax memberAccess)
    {
        if (memberAccess.Expression is not MemberAccessExpressionSyntax containing)
            return false;

        if (containing.Name.Identifier.Text != "Naxl")
            return false;

        if (containing.Expression is not MemberAccessExpressionSyntax ns)
            return false;

        return ns.Name.Identifier.Text == "Core";
    }

    private static ITypeSymbol GetContainingType(InvocationExpressionSyntax invocation, SemanticModel semanticModel)
    {
        var current = invocation.Parent;
        while (current is not null)
        {
            if (current is TypeDeclarationSyntax typeDecl)
            {
                var symbol = semanticModel.GetDeclaredSymbol(typeDecl);
                if (symbol is ITypeSymbol typeSymbol)
                    return typeSymbol;
            }
            current = current.Parent;
        }

        var invocationSymbol = semanticModel.GetSymbolInfo(invocation).Symbol;
        return invocationSymbol?.ContainingType ?? (ITypeSymbol)semanticModel.Compilation.GlobalNamespace;
    }
}

internal sealed record NaxlDoInvocationModel(
    InvocationExpressionSyntax Invocation,
    LambdaExpressionSyntax Lambda,
    ClauseDependencyModel[] Dependencies,
    ImmutableList<GenerationError> ParseErrors,
    ITypeSymbol ContainingType,
    InterceptableLocation? InterceptableLocation,
    SemanticModel SemanticModel);

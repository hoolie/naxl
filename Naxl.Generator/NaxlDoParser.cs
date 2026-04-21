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

        if (!IsNaxlDoMethod(memberAccess, context.SemanticModel))
            return null;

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

        var dependencies = Generator.Parse.FromQuerySyntaxClauses(parsedQuery, context.SemanticModel);
        if (dependencies is null)
            return null;

        var doSymbol = context.SemanticModel.GetSymbolInfo(memberAccess).Symbol as IMethodSymbol;
        if (doSymbol is null)
            return null;

        var containingType = GetContainingType(invocation, context.SemanticModel);
        var location = context.SemanticModel.GetInterceptableLocation(invocation);

        return new NaxlDoInvocationModel(
            Invocation: invocation,
            DoSymbol: doSymbol,
            Lambda: lambdaArg,
            QueryExpression: queryExpr,
            Dependencies: dependencies.ToArray(),
            ContainingType: containingType,
            InterceptableLocation: location,
            SyntaxTree: invocation.SyntaxTree);
    }

    private static bool IsNaxlDoMethod(MemberAccessExpressionSyntax memberAccess, SemanticModel semanticModel)
    {
        if (memberAccess.Expression is not MemberAccessExpressionSyntax containing)
            return false;

        if (containing.Name.Identifier.Text != "Naxl")
            return false;

        if (containing.Expression is not MemberAccessExpressionSyntax ns)
            return false;

        if (ns.Name.Identifier.Text != "Core")
            return false;

        return true;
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
    IMethodSymbol DoSymbol,
    LambdaExpressionSyntax Lambda,
    QueryExpressionSyntax QueryExpression,
    ClauseDependencyModel[] Dependencies,
    ITypeSymbol ContainingType,
    InterceptableLocation? InterceptableLocation,
    SyntaxTree SyntaxTree);

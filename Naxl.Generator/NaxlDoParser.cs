using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

internal static class NaxlDoParser
{
    public static NaxlDoInvocationModel? Parse(InvocationExpressionSyntax invocation, SemanticModel semanticModel)
    {
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            return null;

        if (memberAccess.Name.Identifier.Text != "Do")
            return null;

        var doSymbol = semanticModel.GetSymbolInfo(memberAccess).Symbol as IMethodSymbol;
        if (doSymbol is null)
            return null;

        if (!IsNaxlDoMethod(doSymbol))
            return null;

        if (invocation.ArgumentList.Arguments.Count == 0)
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

        var dependencies = Generator.Parse.FromQuerySyntaxClauses(parsedQuery, semanticModel);
        if (dependencies is null)
            return null;

        var containingType = semanticModel.GetSymbolInfo(invocation).Symbol?.ContainingType;
        var location = semanticModel.GetInterceptableLocation(invocation);

        return new NaxlDoInvocationModel(
            Invocation: invocation,
            DoSymbol: doSymbol,
            Lambda: lambdaArg,
            QueryExpression: queryExpr,
            Dependencies: dependencies.ToArray(),
            ContainingType: containingType!,
            InterceptableLocation: location,
            SyntaxTree: invocation.SyntaxTree);
    }

    private static bool IsNaxlDoMethod(IMethodSymbol symbol)
    {
        if (symbol.ContainingType.Name != "Naxl")
            return false;
        if (symbol.ContainingType.ContainingNamespace?.Name != "Core")
            return false;
        return true;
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

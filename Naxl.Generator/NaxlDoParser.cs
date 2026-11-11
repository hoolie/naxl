using System.Collections.Immutable;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

internal static class NaxlDoParser
{
    private const int MaxCapturedArgumentCount = 10;

    public static bool IsCandidate(SyntaxNode node) =>
        node is InvocationExpressionSyntax
        {
            Expression: MemberAccessExpressionSyntax
            {
                Name.Identifier.Text: "Do"
            } memberAccess
        }
        && IsNaxlDoMethod(memberAccess);

    public static Result<NaxlDoInvocationModel, ImmutableList<GenerationError>> TryParse(GeneratorSyntaxContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var memberAccess = (MemberAccessExpressionSyntax)invocation.Expression;
        var location = invocation.GetLocation();

        var args = invocation.ArgumentList.Arguments;
        if (args.Count == 0)
            return InvalidInvocation("Naxl.Do(...) requires at least one argument.", location);

        if (args.Count > MaxCapturedArgumentCount + 1)
            return InvalidInvocation($"Naxl.Do(...) supports at most {MaxCapturedArgumentCount} captured arguments before the lambda.", location);

        var lambdaArg = args[args.Count - 1].Expression as LambdaExpressionSyntax;

        if (lambdaArg is null)
            return InvalidInvocation("Naxl.Do(...) requires the final argument to be a lambda expression.", location);

        var lambdaBody = lambdaArg.Body;
        if (lambdaBody is not QueryExpressionSyntax queryExpr)
            return InvalidInvocation("Naxl.Do(...) currently requires a query-expression lambda body.", location);

        var parsedQuery = QuerySyntaxClauses.FromQueryExpressionSyntax(queryExpr);
        if (parsedQuery is null)
            return InvalidInvocation("Could not parse the query-expression body passed to Naxl.Do(...).", location);

        var dependencies = ClauseDependencies.FromQuerySyntaxClauses(parsedQuery, context.SemanticModel);
        var doSymbol = context.SemanticModel.GetSymbolInfo(memberAccess).Symbol as IMethodSymbol;
        if (doSymbol is null)
            return InvalidInvocation("Could not resolve the Naxl.Do(...) method symbol.", location);

        var containingType = GetContainingType(invocation, context.SemanticModel);
        var interceptableLocation = context.SemanticModel.GetInterceptableLocation(invocation);

        return dependencies.Map(parsedDependencies => new NaxlDoInvocationModel(
            Invocation: invocation,
            Lambda: lambdaArg,
            Dependencies: OptimizeDependencies.RewriteAnnotatedCalls(parsedDependencies, context.SemanticModel).ToArray(),
            ContainingType: containingType,
            InterceptableLocation: interceptableLocation,
            SemanticModel: context.SemanticModel));
    }

    private static Result<NaxlDoInvocationModel, ImmutableList<GenerationError>> InvalidInvocation(
        string message,
        Location? location = null) =>
        Result.Failure<NaxlDoInvocationModel, ImmutableList<GenerationError>>(
            [new GenerationError(GeneratorDiagnostics.InvalidInvocationData, message) { Location = location }]);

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
    ITypeSymbol ContainingType,
    InterceptableLocation? InterceptableLocation,
    SemanticModel SemanticModel)
{
    public IReadOnlyList<ArgumentSyntax> CapturedArguments =>
        Invocation.ArgumentList.Arguments.Take(Invocation.ArgumentList.Arguments.Count - 1).ToArray();
}

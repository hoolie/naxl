using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

internal sealed record NaxlOptimizeMethodModel(
    string Key,
    string ContainingNamespace,
    string ContainingTypeName,
    string ContainingTypeDeclaration,
    string Accessibility,
    string ReturnType,
    string ParameterList,
    string OptimizedMethodName,
    string Body,
    IReadOnlyList<string> Usings,
    Location Location);

internal static class NaxlOptimizeMethodParser
{
    public const string AttributeMetadataName = NaxlOptimizeMetadata.AttributeMetadataName;

    public static Result<NaxlOptimizeMethodModel, ImmutableList<GenerationError>> TryParse(
        GeneratorAttributeSyntaxContext context)
    {
        if (context.TargetNode is not MethodDeclarationSyntax methodDecl)
            return Failure("The [Naxl.Core.Optimize] attribute can only be applied to methods.", context.TargetNode.GetLocation());

        var location = methodDecl.Identifier.GetLocation();
        var methodSymbol = context.TargetSymbol as IMethodSymbol;
        if (methodSymbol is null)
            return Failure("Could not resolve the annotated method symbol.", location);

        if (!NaxlOptimizeMetadata.IsOptimizable(methodSymbol, out var reason))
            return Failure($"[Naxl.Core.Optimize] {reason}", location);

        if (methodDecl.ExpressionBody?.Expression is not QueryExpressionSyntax queryExpr)
            return Failure("[Naxl.Core.Optimize] requires an expression body that is a query expression.", location);

        var parsedQuery = QuerySyntaxClauses.FromQueryExpressionSyntax(queryExpr);
        if (parsedQuery is null)
            return Failure("Could not parse the query-expression body of the annotated method.", location);

        return ClauseDependencies
            .FromQuerySyntaxClauses(parsedQuery, context.SemanticModel)
            .Bind<ImmutableList<ClauseDependencyModel>, NaxlOptimizeMethodModel, ImmutableList<GenerationError>>(dependencies =>
                PlanSegments.Build(
                        QuerySegments.Split(
                            OptimizeDependencies.RewriteAnnotatedCalls(dependencies, context.SemanticModel).ToArray()))
                    .Bind<PlanModel, NaxlOptimizeMethodModel, ImmutableList<GenerationError>>(plan =>
                    {
                        try
                        {
                            var (bodySyntax, _) = Plan.Render(plan);
                            var containingType = methodSymbol.ContainingType;

                            return Result.Success<NaxlOptimizeMethodModel, ImmutableList<GenerationError>>(
                                new NaxlOptimizeMethodModel(
                                    Key: GetKey(methodSymbol),
                                    ContainingNamespace: containingType.ContainingNamespace?.ToDisplayString() ?? string.Empty,
                                    ContainingTypeName: containingType.Name,
                                    ContainingTypeDeclaration: GetContainingTypeDeclaration(containingType),
                                    Accessibility: GetAccessibility(containingType.DeclaredAccessibility),
                                    ReturnType: methodDecl.ReturnType.ToString(),
                                    ParameterList: methodDecl.ParameterList.ToString(),
                                    OptimizedMethodName: methodSymbol.Name + "_Optimized",
                                    Body: bodySyntax.ToFullString(),
                                    Usings: GetUsings(methodDecl),
                                    Location: location));
                        }
                        catch (Exception ex)
                        {
                            return Failure($"Failed to render optimized method: {ex.Message}", location);
                        }
                    }));
    }

    public static string GetKey(IMethodSymbol methodSymbol) =>
        methodSymbol.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
        + "."
        + methodSymbol.Name
        + "("
        + string.Join(",", methodSymbol.Parameters.Select(static parameter =>
            parameter.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)))
        + ")";

    private static IReadOnlyList<string> GetUsings(SyntaxNode node)
    {
        var root = node.SyntaxTree.GetCompilationUnitRoot();
        return root.Usings
            .Select(static directive => directive.ToFullString().Trim())
            .Where(static directive => !string.IsNullOrWhiteSpace(directive))
            .ToArray();
    }

    private static string GetContainingTypeDeclaration(INamedTypeSymbol containingType)
    {
        var kind = containingType switch
        {
            { IsRecord: true, IsValueType: true } => "record struct",
            { IsRecord: true } => "record",
            { TypeKind: TypeKind.Struct } => "struct",
            { TypeKind: TypeKind.Interface } => "interface",
            _ => "class"
        };

        return containingType.IsStatic ? $"static partial {kind}" : $"partial {kind}";
    }

    private static string GetAccessibility(Accessibility accessibility) =>
        accessibility switch
        {
            Accessibility.Public => "public",
            Accessibility.Internal => "internal",
            Accessibility.Private => "private",
            Accessibility.Protected => "protected",
            Accessibility.ProtectedOrInternal => "protected internal",
            Accessibility.ProtectedAndInternal => "private protected",
            _ => "internal"
        };

    private static Result<NaxlOptimizeMethodModel, ImmutableList<GenerationError>> Failure(
        string message,
        Location location) =>
        Result.Failure<NaxlOptimizeMethodModel, ImmutableList<GenerationError>>(
            [new GenerationError(GeneratorDiagnostics.InvalidOptimizeTarget, message) { Location = location }]);
}

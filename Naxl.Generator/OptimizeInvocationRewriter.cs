using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Naxl.Generator;

/// <summary>
///     Rewrites invocations of <c>[Naxl.Core.Optimize]</c> methods to their generated
///     <c>_Optimized</c> variants so that optimized bodies compose transitively.
/// </summary>
internal sealed class OptimizeInvocationRewriter(SemanticModel semanticModel) : CSharpSyntaxRewriter
{
    public override SyntaxNode? VisitInvocationExpression(InvocationExpressionSyntax node)
    {
        var visited = (InvocationExpressionSyntax)base.VisitInvocationExpression(node)!;

        if (semanticModel.GetSymbolInfo(node).Symbol is not IMethodSymbol method)
            return visited;

        if (!NaxlOptimizeMetadata.ShouldRedirectCall(method))
            return visited;

        var renamed = Rename(visited.Expression, method.Name + "_Optimized");
        return renamed is null ? visited : visited.WithExpression(renamed);
    }

    private static ExpressionSyntax? Rename(ExpressionSyntax expression, string newName) =>
        expression switch
        {
            MemberAccessExpressionSyntax member => member.WithName(
                IdentifierName(newName).WithTriviaFrom(member.Name)),
            IdentifierNameSyntax identifier => IdentifierName(newName).WithTriviaFrom(identifier),
            _ => null
        };
}

internal static class OptimizeDependencies
{
    public static IReadOnlyList<ClauseDependencyModel> RewriteAnnotatedCalls(
        IReadOnlyList<ClauseDependencyModel> dependencies,
        SemanticModel semanticModel)
    {
        var rewriter = new OptimizeInvocationRewriter(semanticModel);
        return dependencies.Select(dependency => Rewrite(dependency, rewriter)).ToArray();
    }

    private static ClauseDependencyModel Rewrite(
        ClauseDependencyModel dependency,
        OptimizeInvocationRewriter rewriter) =>
        dependency switch
        {
            FromDependency fromDep => fromDep with { Syntax = Visit(rewriter, fromDep.Syntax) },
            LetDependency let => let with { Syntax = Visit(rewriter, let.Syntax) },
            SelectDependency select => select with { Syntax = Visit(rewriter, select.Syntax) },
            WhereDependency where => where with { Syntax = Visit(rewriter, where.Syntax) },
            MergeDependency merge => merge with
            {
                Children = merge.Children.Select(child => Rewrite(child, rewriter)).ToArray()
            },
            _ => dependency
        };

    private static ExpressionSyntax Visit(OptimizeInvocationRewriter rewriter, ExpressionSyntax syntax) =>
        (ExpressionSyntax)rewriter.Visit(syntax)!;
}

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

internal static class NaxlOptimizeMetadata
{
    public const string AttributeMetadataName = "Naxl.Core.OptimizeAttribute";

    private static readonly ConditionalWeakTable<Compilation, ImmutableHashSet<string>> AnnotatedNames = new();

    public static bool HasOptimizeAttribute(IMethodSymbol method) =>
        method.GetAttributes().Any(static attribute =>
            attribute.AttributeClass?.ToDisplayString() == AttributeMetadataName);

    /// <summary>
    ///     Returns the (purely syntactic) names of all methods decorated with <c>[Optimize]</c> in
    ///     <paramref name="compilation" />. Used to cheaply pre-filter call-site candidates before
    ///     any semantic binding happens, so invocations are only bound when they can possibly
    ///     target an optimized method. Cached per compilation.
    /// </summary>
    public static ImmutableHashSet<string> GetAnnotatedMethodNames(Compilation compilation) =>
        AnnotatedNames.GetValue(compilation, static current =>
        {
            var builder = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal);
            foreach (var tree in current.SyntaxTrees)
                foreach (var method in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
                    if (HasOptimizeAttributeSyntax(method))
                        builder.Add(method.Identifier.ValueText);

            return builder.ToImmutable();
        });

    private static bool HasOptimizeAttributeSyntax(MethodDeclarationSyntax method) =>
        method.AttributeLists
            .SelectMany(static list => list.Attributes)
            .Select(static attribute => attribute.Name switch
            {
                QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
                AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
                SimpleNameSyntax simple => simple.Identifier.ValueText,
                _ => null
            })
            .Any(static last => last is "Optimize" or "OptimizeAttribute");

    /// <summary>
    ///     Determines whether <paramref name="method" /> can be turned into an optimized
    ///     <c>_Optimized</c> variant. This is the single source of truth shared by the method
    ///     parser and the call-site redirector, so both agree on which methods get a generated
    ///     counterpart.
    /// </summary>
    public static bool IsOptimizable(IMethodSymbol method, out string reason)
    {
        reason = string.Empty;

        if (method.MethodKind != MethodKind.Ordinary)
        {
            reason = "can only be applied to ordinary methods.";
            return false;
        }

        if (!method.IsStatic)
        {
            reason = "requires a static method.";
            return false;
        }

        if (method.IsGenericMethod || method.ContainingType.TypeParameters.Length > 0)
        {
            reason = "does not support generic methods or generic containing types.";
            return false;
        }

        if (method.ContainingType.ContainingType is not null)
        {
            reason = "does not support methods declared in nested types.";
            return false;
        }

        if (!IsPartial(method.ContainingType))
        {
            reason = "requires the containing type to be declared 'partial'.";
            return false;
        }

        if (!HasQueryExpressionBody(method))
        {
            reason = "requires an expression body that is a query expression.";
            return false;
        }

        return true;
    }

    /// <summary>
    ///     Determines whether a call to <paramref name="method" /> should be redirected to its
    ///     generated <c>_Optimized</c> variant. Only source-declared methods that are themselves
    ///     optimizable have a generated counterpart in this compilation.
    /// </summary>
    public static bool ShouldRedirectCall(IMethodSymbol method) =>
        HasOptimizeAttribute(method) && IsOptimizable(method, out _);

    public static bool IsPartial(INamedTypeSymbol type) =>
        type.DeclaringSyntaxReferences
            .Select(static reference => reference.GetSyntax())
            .OfType<TypeDeclarationSyntax>()
            .Any(static declaration => declaration.Modifiers.Any(SyntaxKind.PartialKeyword));

    private static bool HasQueryExpressionBody(IMethodSymbol method) =>
        method.DeclaringSyntaxReferences
            .Select(static reference => reference.GetSyntax())
            .OfType<MethodDeclarationSyntax>()
            .Any(static declaration => declaration.ExpressionBody?.Expression is QueryExpressionSyntax);
}

using System.Collections.Generic;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;


internal abstract record ClauseDependencyModel(
    IReadOnlyList<string> DependsOn);


internal abstract record ProjectionDependency(ExpressionSyntax Syntax, IReadOnlyList<string> DependsOn)
    : ClauseDependencyModel(DependsOn);


internal sealed record FromDependency(
    string BoundName,
    ExpressionSyntax Syntax,
    IReadOnlyList<string> DependsOn)
    : ClauseDependencyModel(DependsOn);

internal sealed record LetDependency(
    string BoundName,
    ExpressionSyntax Syntax,
    IReadOnlyList<string> DependsOn)
    : ProjectionDependency(Syntax, DependsOn);

internal sealed record SelectDependency(
    ExpressionSyntax Syntax,
    IReadOnlyList<string> DependsOn)
    : ProjectionDependency(Syntax, DependsOn);


internal sealed record WhereDependency(
    ExpressionSyntax Syntax,
    IReadOnlyList<string> DependsOn)
    : ProjectionDependency(Syntax, DependsOn);



internal sealed record MergeDependency(
    IReadOnlyList<ClauseDependencyModel> Children,
    IReadOnlyList<string> DependsOn) : ClauseDependencyModel(DependsOn);

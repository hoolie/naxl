using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

sealed record NaxlExpressionModel(
    MethodDeclarationSyntax Declaration,
    IMethodSymbol MethodSymbol,
    ClauseDependencyModel[] Dependencies);
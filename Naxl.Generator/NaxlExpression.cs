using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

internal static class NaxlExpression
{
    
    public static NaxlExpressionModel? Parse(GeneratorAttributeSyntaxContext context)
    {
        if (context.TargetNode is not MethodDeclarationSyntax declaration)
            return null;

        // var symbolInfo = context.SemanticModel.GetSymbolInfo(declaration.ReturnType);

        var methodSymbol = context.SemanticModel.GetDeclaredSymbol(declaration) as IMethodSymbol;

        if (methodSymbol is null)
            return null;

        var arrowBody = declaration.ExpressionBody;
        if (arrowBody is null)
            return null;

        if (arrowBody.Expression is not QueryExpressionSyntax querySyntax)
            return null;

        var parsedQuery = QuerySyntaxClauses.FromQueryExpressionSyntax(querySyntax);
        if (parsedQuery is null)
            return null;

        var dependencies = Generator.Parse.FromQuerySyntaxClauses(parsedQuery, context.SemanticModel);
        if (dependencies is null)
            return null;

        // var freeVariables = FindFreeVariables(dependencies.ToArray());
        // var resultTypeName = symbolInfo.Symbol?.ToDisplayString() ?? "global::System.Object";

        return new NaxlExpressionModel(
            declaration,
            methodSymbol,
            dependencies.ToArray());
    }
}
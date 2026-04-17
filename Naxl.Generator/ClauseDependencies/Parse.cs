using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

internal static partial class Parse
{
    public static List<ClauseDependencyModel>? FromQuerySyntaxClauses(
        QuerySyntaxClause[] parsedQuery,
        SemanticModel semanticModel)
    {
        var boundSymbols = new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default);

        var dependencies = new List<ClauseDependencyModel>();


        foreach (var clause in parsedQuery)
            switch (clause)
            {
                case FromClause fromClause:
                {
                    var dependsOn = FindReferencedBoundSymbols(
                            fromClause.Syntax.Expression,
                            semanticModel,
                            boundSymbols)
                        .Select(symbol => boundSymbols[symbol])
                        .Distinct()
                        .ToArray();

                    var declared = semanticModel.GetDeclaredSymbol(fromClause.Syntax);
                    if (declared is null)
                        return null;

                    dependencies.Add(new FromDependency(
                        fromClause.Identifier,
                        fromClause.Syntax.Expression,
                        dependsOn));

                    boundSymbols[declared] = fromClause.Identifier;
                    break;
                }

                case LetClause letClause:
                {
                    var dependsOn = FindReferencedBoundSymbols(
                            letClause.Syntax.Expression,
                            semanticModel,
                            boundSymbols)
                        .Select(symbol => boundSymbols[symbol])
                        .Distinct()
                        .ToArray();

                    var declared = semanticModel.GetDeclaredSymbol(letClause.Syntax);
                    if (declared is null)
                        return null;

                    dependencies.Add(new LetDependency(
                        letClause.Identifier,
                        letClause.Syntax.Expression,
                        dependsOn));

                    boundSymbols[declared] = letClause.Identifier;
                    break;
                }
                case SelectClause selectClause:
                {
                    var dependsOn = FindReferencedBoundSymbols(
                            selectClause.Syntax.Expression,
                            semanticModel,
                            boundSymbols)
                        .Select(symbol => boundSymbols[symbol])
                        .Distinct()
                        .ToArray();

                    dependencies.Add(new SelectDependency(
                        selectClause.Syntax.Expression,
                        dependsOn));

                    break;
                }
                default:
                    return null;
            }

        return dependencies;
    }


    private static IReadOnlyList<ISymbol> FindReferencedBoundSymbols(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        IReadOnlyDictionary<ISymbol, string> previouslyBoundSymbols)
    {
        var found = new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default);

        foreach (var identifier in expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
        {
            var symbolInfo = semanticModel.GetSymbolInfo(identifier);
            var symbol = symbolInfo.Symbol ?? symbolInfo.CandidateSymbols.FirstOrDefault();
            if (symbol is null)
                continue;

            if (previouslyBoundSymbols.TryGetValue(symbol, out var boundSymbol)) found[symbol] = boundSymbol;
        }

        return found.Keys.ToArray();
    }
}
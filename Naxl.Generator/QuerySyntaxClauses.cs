using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

public static class QuerySyntaxClauses
{
    
    public static QuerySyntaxClause[]? FromQueryExpressionSyntax(QueryExpressionSyntax query)
    {
        if (query.Body.SelectOrGroup is not SelectClauseSyntax selectClause)
            return null;


        QuerySyntaxClause?[] parsed =
        [
            new FromClause(
                query.FromClause.Identifier.ValueText,
                query.FromClause),

            ..query.Body.Clauses.Select(clause =>
                clause switch
                {
                    FromClauseSyntax fromClause =>
                        (QuerySyntaxClause)new FromClause(
                            fromClause.Identifier.ValueText,
                            fromClause),

                    LetClauseSyntax letClause =>
                        new LetClause(
                            letClause.Identifier.ValueText,
                            letClause),

                    WhereClauseSyntax whereClause =>
                        new WhereClause(
                            whereClause),

                    // todo: yield warning for unsupported query clauses instead of returning null
                    _ => null
                }),
            new SelectClause(
                selectClause)
        ];


        if (parsed.Any(x => x is null))
            return null;

        return (query.Body.Continuation is not null ? null : parsed)!;
    }
}

using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

public abstract record QuerySyntaxClause;
sealed record FromClause(
    string Identifier,
    FromClauseSyntax Syntax) : QuerySyntaxClause;

sealed record LetClause(
    string Identifier,
    LetClauseSyntax Syntax) : QuerySyntaxClause;

sealed record SelectClause(
    SelectClauseSyntax Syntax) : QuerySyntaxClause;

sealed record WhereClause(
    WhereClauseSyntax Syntax) : QuerySyntaxClause;


using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

internal static partial class ClauseDependencies
{
    public static Result<ImmutableList<ClauseDependencyModel>, ImmutableList<GenerationError>> FromQuerySyntaxClauses(
        QuerySyntaxClause[] parsedQuery,
        SemanticModel semanticModel) =>
        parsedQuery.Aggregate(
                ParseResults.Success(ParseState.Empty),
                (state, clause) => state.Bind(current => ParseClause(clause, semanticModel, current)))
            .Map(static state => state.Dependencies);

    private static Result<ParseState, ImmutableList<GenerationError>> ParseClause(
        QuerySyntaxClause clause,
        SemanticModel semanticModel,
        ParseState state) =>
        clause switch
        {
            FromClause fromClause => ParseFromClause(fromClause, semanticModel, state),
            LetClause letClause => ParseLetClause(letClause, semanticModel, state),
            WhereClause whereClause => ParseWhereClause(whereClause, semanticModel, state),
            SelectClause selectClause => ParseSelectClause(selectClause, semanticModel, state),
            _ => ParseResults.UnsupportedClause<ParseState>(clause.GetType().Name)
        };

    private static Result<ParseState, ImmutableList<GenerationError>> ParseFromClause(
        FromClause fromClause,
        SemanticModel semanticModel,
        ParseState state)
    {
        var dependsOn = FindReferencedBoundSymbols(fromClause.Syntax.Expression, semanticModel, state.BoundSymbols)
            .Select(symbol => state.BoundSymbols[symbol])
            .Distinct()
            .ToImmutableArray();

        var declared = semanticModel.GetDeclaredSymbol(fromClause.Syntax);
        if (declared is null)
            return ParseResults.MissingDeclaredSymbol<ParseState>(fromClause.Identifier);

        return ParseResults.Success(state with
        {
            BoundSymbols = state.BoundSymbols.Add(declared, fromClause.Identifier),
            Dependencies = state.Dependencies.Add(new FromDependency(
                fromClause.Identifier,
                fromClause.Syntax.Expression,
                dependsOn))
        });
    }

    private static Result<ParseState, ImmutableList<GenerationError>> ParseLetClause(
        LetClause letClause,
        SemanticModel semanticModel,
        ParseState state)
    {
        var dependsOn = FindReferencedBoundSymbols(letClause.Syntax.Expression, semanticModel, state.BoundSymbols)
            .Select(symbol => state.BoundSymbols[symbol])
            .Distinct()
            .ToImmutableArray();

        var declared = semanticModel.GetDeclaredSymbol(letClause.Syntax);
        if (declared is null)
            return ParseResults.MissingDeclaredSymbol<ParseState>(letClause.Identifier);

        return ParseResults.Success(state with
        {
            BoundSymbols = state.BoundSymbols.Add(declared, letClause.Identifier),
            Dependencies = state.Dependencies.Add(new LetDependency(
                letClause.Identifier,
                letClause.Syntax.Expression,
                dependsOn))
        });
    }

    private static Result<ParseState, ImmutableList<GenerationError>> ParseSelectClause(
        SelectClause selectClause,
        SemanticModel semanticModel,
        ParseState state)
    {
        var dependsOn = FindReferencedBoundSymbols(selectClause.Syntax.Expression, semanticModel, state.BoundSymbols)
            .Select(symbol => state.BoundSymbols[symbol])
            .Distinct()
            .ToImmutableArray();

        return ParseResults.Success(state with
        {
            Dependencies = state.Dependencies.Add(new SelectDependency(
                selectClause.Syntax.Expression,
                dependsOn))
        });
    }

    private static Result<ParseState, ImmutableList<GenerationError>> ParseWhereClause(
        WhereClause whereClause,
        SemanticModel semanticModel,
        ParseState state)
    {
        var dependsOn = FindReferencedBoundSymbols(whereClause.Syntax.Condition, semanticModel, state.BoundSymbols)
            .Select(symbol => state.BoundSymbols[symbol])
            .Distinct()
            .ToImmutableArray();

        return ParseResults.Success(state with
        {
            Dependencies = state.Dependencies.Add(new WhereDependency(
                whereClause.Syntax.Condition,
                dependsOn))
        });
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

    private static class ParseResults
    {
        public static Result<TSuccess, ImmutableList<GenerationError>> Success<TSuccess>(TSuccess value) =>
            Result.Success<TSuccess, ImmutableList<GenerationError>>(value);

        public static Result<TSuccess, ImmutableList<GenerationError>> MissingDeclaredSymbol<TSuccess>(
            string identifier) =>
            Failure<TSuccess>($"Could not resolve the declared symbol for query clause '{identifier}'.");

        public static Result<TSuccess, ImmutableList<GenerationError>> UnsupportedClause<TSuccess>(
            string clauseType) =>
            Failure<TSuccess>($"Unsupported query clause '{clauseType}' encountered during dependency parsing.");

        private static Result<TSuccess, ImmutableList<GenerationError>> Failure<TSuccess>(
            string message) =>
            Result.Failure<TSuccess, ImmutableList<GenerationError>>(
                [new GenerationError(GeneratorDiagnostics.InvalidInvocationData, message)]);
    }

    private sealed record ParseState(
        ImmutableDictionary<ISymbol, string> BoundSymbols,
        ImmutableList<ClauseDependencyModel> Dependencies)
    {
        public static ParseState Empty { get; } = new(
            ImmutableDictionary<ISymbol, string>.Empty.WithComparers(SymbolEqualityComparer.Default),
            ImmutableList<ClauseDependencyModel>.Empty);
    }
}

namespace Naxl.Generator;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal sealed class ContextAccessRewriter : CSharpSyntaxRewriter
{
    private readonly string _contextParameterName;
    private readonly ImmutableHashSet<string> _queryBoundNames;

    // Namen, die im aktuell besuchten Teilbaum lokal gebunden wurden und daher
    // NICHT zu ctx.<name> umgeschrieben werden dürfen.
    private readonly Stack<HashSet<string>> _localScopes = new();

    public ContextAccessRewriter(
        IEnumerable<string> queryBoundNames,
        string contextParameterName = "ctx")
    {
        _queryBoundNames = queryBoundNames.ToImmutableHashSet(StringComparer.Ordinal);
        _contextParameterName = contextParameterName;
    }

    public ExpressionSyntax Rewrite(ExpressionSyntax expression)
        => (ExpressionSyntax)Visit(expression);

    public override SyntaxNode? VisitSimpleLambdaExpression(SimpleLambdaExpressionSyntax node)
    {
        PushScope(node.Parameter.Identifier.ValueText);
        var rewritten = (SimpleLambdaExpressionSyntax)base.VisitSimpleLambdaExpression(node)!;
        PopScope();
        return rewritten;
    }

    public override SyntaxNode? VisitParenthesizedLambdaExpression(ParenthesizedLambdaExpressionSyntax node)
    {
        PushScope(node.ParameterList.Parameters.Select(p => p.Identifier.ValueText));
        var rewritten = (ParenthesizedLambdaExpressionSyntax)base.VisitParenthesizedLambdaExpression(node)!;
        PopScope();
        return rewritten;
    }

    public override SyntaxNode? VisitAnonymousMethodExpression(AnonymousMethodExpressionSyntax node)
    {
        var parameterNames =
            node.ParameterList?.Parameters.Select(p => p.Identifier.ValueText)
            ?? Enumerable.Empty<string>();

        PushScope(parameterNames);
        var rewritten = (AnonymousMethodExpressionSyntax)base.VisitAnonymousMethodExpression(node)!;
        PopScope();
        return rewritten;
    }

    public override SyntaxNode? VisitQueryExpression(QueryExpressionSyntax node)
    {
        // Sicherheitsmaßnahme: innere Query-Ausdrücke haben ihre eigenen Range-Variablen.
        // Die fassen wir hier als neue lokale Scope-Grenze auf.
        PushScope();
        var rewritten = (QueryExpressionSyntax)base.VisitQueryExpression(node)!;
        PopScope();
        return rewritten;
    }

    public override SyntaxNode? VisitFromClause(FromClauseSyntax node)
    {
        // Expression zuerst besuchen, danach Variable in Scope aufnehmen.
        // Denn "from x in expr" bindet x nicht innerhalb von expr.
        var rewrittenExpression = (ExpressionSyntax)Visit(node.Expression)!;
        var rewritten = node.WithExpression(rewrittenExpression);

        AddLocal(node.Identifier.ValueText);
        return rewritten;
    }

    public override SyntaxNode? VisitLetClause(LetClauseSyntax node)
    {
        // Gleiches Prinzip: Ausdruck zuerst, danach BoundName in Scope.
        var rewrittenExpression = (ExpressionSyntax)Visit(node.Expression)!;
        var rewritten = node.WithExpression(rewrittenExpression);

        AddLocal(node.Identifier.ValueText);
        return rewritten;
    }

    public override SyntaxNode? VisitJoinClause(JoinClauseSyntax node)
    {
        // join x in ... on ... equals ...
        // x ist erst NACH dem in-Ausdruck und den Key-Selektoren gebunden.
        var rewrittenInExpression = (ExpressionSyntax)Visit(node.InExpression)!;
        var rewrittenLeft = (ExpressionSyntax)Visit(node.LeftExpression)!;
        var rewrittenRight = (ExpressionSyntax)Visit(node.RightExpression)!;

        var rewritten = node
            .WithInExpression(rewrittenInExpression)
            .WithLeftExpression(rewrittenLeft)
            .WithRightExpression(rewrittenRight);

        AddLocal(node.Identifier.ValueText);
        return rewritten;
    }

    public override SyntaxNode? VisitJoinIntoClause(JoinIntoClauseSyntax node)
    {
        AddLocal(node.Identifier.ValueText);
        return base.VisitJoinIntoClause(node);
    }

    public override SyntaxNode? VisitQueryContinuation(QueryContinuationSyntax node)
    {
        AddLocal(node.Identifier.ValueText);
        return base.VisitQueryContinuation(node);
    }

    public override SyntaxNode? VisitVariableDeclarator(VariableDeclaratorSyntax node)
    {
        // "var x = ..." -> Initializer zuerst, dann x binden.
        var rewritten = node;

        if (node.Initializer is not null)
        {
            var rewrittenInitializer = (EqualsValueClauseSyntax)Visit(node.Initializer)!;
            rewritten = rewritten.WithInitializer(rewrittenInitializer);
        }

        AddLocal(node.Identifier.ValueText);
        return rewritten;
    }

    public override SyntaxNode? VisitDeclarationExpression(DeclarationExpressionSyntax node)
    {
        // z. B. deconstruction patterns
        var names = FindDeclaredNames(node.Designation);
        PushScope(names);
        var rewritten = (DeclarationExpressionSyntax)base.VisitDeclarationExpression(node)!;
        PopScope();
        return rewritten;
    }

    public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node)
    {
        var name = node.Identifier.ValueText;

        if (!_queryBoundNames.Contains(name))
            return node;

        if (string.Equals(name, _contextParameterName, StringComparison.Ordinal))
            return node;

        if (IsShadowed(name))
            return node;

        if (IsInDeclarationContext(node))
            return node;

        if (IsMemberAccessName(node))
            return node;

        if (IsQualifiedNamePart(node))
            return node;

        if (IsTypeSyntaxIdentifier(node))
            return node;

        return SyntaxFactory.MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                SyntaxFactory.IdentifierName(_contextParameterName),
                SyntaxFactory.IdentifierName(name))
            .WithTriviaFrom(node);
    }

    private void PushScope(params string[] names)
        => PushScope((IEnumerable<string>)names);

    private void PushScope(IEnumerable<string> names)
    {
        var scope = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (!string.IsNullOrWhiteSpace(name))
                scope.Add(name);
        }

        _localScopes.Push(scope);
    }

    private void PushScope()
        => _localScopes.Push(new HashSet<string>(StringComparer.Ordinal));

    private void PopScope()
        => _localScopes.Pop();

    private void AddLocal(string name)
    {
        if (_localScopes.Count == 0)
            PushScope();

        _localScopes.Peek().Add(name);
    }

    private bool IsShadowed(string name)
        => _localScopes.Any(scope => scope.Contains(name));

    private static bool IsMemberAccessName(IdentifierNameSyntax node)
    {
        // Nicht das rechte Ende von "foo.Bar" anfassen.
        // Sonst würde aus "ctx.a" fälschlich "ctx.ctx.a".
        return node.Parent is MemberAccessExpressionSyntax memberAccess
            && memberAccess.Name == node;
    }

    private static bool IsQualifiedNamePart(IdentifierNameSyntax node)
    {
        return node.Parent is QualifiedNameSyntax qualifiedName
            && qualifiedName.Right == node;
    }

    private static bool IsTypeSyntaxIdentifier(IdentifierNameSyntax node)
    {
        return node.Parent is TypeSyntax;
    }

    private static bool IsInDeclarationContext(IdentifierNameSyntax node)
    {
        return node.Parent switch
        {
            VariableDeclaratorSyntax declarator when declarator.Identifier.ValueText == node.Identifier.ValueText => true,
            SingleVariableDesignationSyntax designation when designation.Identifier.ValueText == node.Identifier.ValueText => true,
            ParameterSyntax parameter when parameter.Identifier.ValueText == node.Identifier.ValueText => true,
            ForEachStatementSyntax forEach when forEach.Identifier.ValueText == node.Identifier.ValueText => true,
            FromClauseSyntax fromClause when fromClause.Identifier.ValueText == node.Identifier.ValueText => true,
            LetClauseSyntax letClause when letClause.Identifier.ValueText == node.Identifier.ValueText => true,
            JoinClauseSyntax joinClause when joinClause.Identifier.ValueText == node.Identifier.ValueText => true,
            JoinIntoClauseSyntax joinInto when joinInto.Identifier.ValueText == node.Identifier.ValueText => true,
            QueryContinuationSyntax continuation when continuation.Identifier.ValueText == node.Identifier.ValueText => true,
            _ => false
        };
    }

    private static IEnumerable<string> FindDeclaredNames(VariableDesignationSyntax designation)
    {
        switch (designation)
        {
            case SingleVariableDesignationSyntax single:
                yield return single.Identifier.ValueText;
                yield break;

            case ParenthesizedVariableDesignationSyntax parenthesized:
                foreach (var variable in parenthesized.Variables)
                {
                    foreach (var name in FindDeclaredNames(variable))
                        yield return name;
                }
                yield break;

            case DiscardDesignationSyntax:
                yield break;
        }
    }
}
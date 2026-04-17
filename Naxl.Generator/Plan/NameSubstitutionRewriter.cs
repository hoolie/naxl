using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

sealed class NameSubstitutionRewriter : CSharpSyntaxRewriter
{
    private readonly Dictionary<string, string> _scope;
    private readonly Stack<HashSet<string>> _shadowed = new();

    public NameSubstitutionRewriter(Dictionary<string, string> scope)
    {
        _scope = scope;
        _shadowed.Push(new HashSet<string>());
    }

    private bool IsShadowed(string name) => _shadowed.Any(s => s.Contains(name));

    public override SyntaxNode? VisitSimpleLambdaExpression(SimpleLambdaExpressionSyntax node)
    {
        _shadowed.Push(new HashSet<string> { node.Parameter.Identifier.Text });
        var result = base.VisitSimpleLambdaExpression(node);
        _shadowed.Pop();
        return result;
    }

    public override SyntaxNode? VisitParenthesizedLambdaExpression(ParenthesizedLambdaExpressionSyntax node)
    {
        _shadowed.Push(new HashSet<string>(node.ParameterList.Parameters
            .Select(p => p.Identifier.Text)
        ));

        var result = base.VisitParenthesizedLambdaExpression(node);
        _shadowed.Pop();
        return result;
    }

    public override SyntaxNode VisitIdentifierName(IdentifierNameSyntax node)
    {
        var name = node.Identifier.Text;

        if (IsShadowed(name))
            return node;

        if (_scope.TryGetValue(name, out var replacement))
            return SyntaxFactory.ParseExpression(replacement).WithTriviaFrom(node);

        return node;
    }
}
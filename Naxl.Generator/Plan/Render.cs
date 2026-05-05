using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Naxl.Generator;

internal static partial class Plan
{
    public static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) Render(PlanModel plan) =>
        plan switch
        {
            BindPlan bindPlan => RenderBind(bindPlan),
            Empty empty => throw new NotImplementedException(),
            MapPlan mapPlan => RenderMap(mapPlan),
            SourcePlan sourcePlan => (
                sourcePlan.Node.Syntax,
                new Dictionary<string, string>
                {
                    { sourcePlan.Node.BoundName, sourcePlan.Node.BoundName }
                }),
            ZipPlan zipPlan => RenderZip(zipPlan),
            _ => throw new ArgumentOutOfRangeException(nameof(plan))
        };

    private static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) RenderBind(BindPlan bindPlan)
    {
        var (inputSyntax, inputScope) = Render(bindPlan.Input);

        var carrierName = inputScope.Count == 1
            ? inputScope.Keys.Single()
            : "ctx";

        var lambdaScope = inputScope.Count == 1
            ? new Dictionary<string, string>
            {
                { inputScope.Keys.Single(), carrierName }
            }
            : inputScope.ToDictionary(kvp => kvp.Key, kvp => $"{carrierName}.{kvp.Key}");

        var boundSyntax = Rewrite(bindPlan.BindNode.Syntax, lambdaScope);

        var mapParam = bindPlan.BindNode.BoundName;

        var members = new List<AnonymousObjectMemberDeclaratorSyntax>();

        foreach (var kvp in lambdaScope)
            members.Add(
                AnonymousObjectMemberDeclarator(
                    NameEquals(IdentifierName(kvp.Key)),
                    ParseExpression(kvp.Value)));

        members.Add(
            AnonymousObjectMemberDeclarator(
                IdentifierName(mapParam)));

        var projection =
            AnonymousObjectCreationExpression(
                SeparatedList(members));

        var mapLambda =
            SimpleLambdaExpression(
                Parameter(Identifier(mapParam)),
                projection);

        var mapCall =
            InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        ParenthesizeIfNeeded(boundSyntax),
                        IdentifierName("Map")))
                .WithArgumentList(
                    ArgumentList(
                        SingletonSeparatedList(
                            Argument(mapLambda))));

        var bindLambda =
            SimpleLambdaExpression(
                Parameter(Identifier(carrierName)),
                mapCall);

        var bindCall =
            InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        ParenthesizeIfNeeded(inputSyntax),
                        IdentifierName("Bind")))
                .WithArgumentList(
                    ArgumentList(
                        SingletonSeparatedList(
                            Argument(bindLambda))));

        var resultScope = new Dictionary<string, string>();
        foreach (var key in inputScope.Keys)
            resultScope[key] = key;

        resultScope[bindPlan.BindNode.BoundName] = bindPlan.BindNode.BoundName;

        return (bindCall, resultScope);
    }


    private static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) RenderMap(MapPlan mapPlan)
    {
        var (inputSyntax, inputScope) = Render(mapPlan.Input);

        var carrierName = inputScope.Count == 1
            ? inputScope.Keys.Single()
            : "ctx";

        var lambdaScope = inputScope.Count == 1
            ? new Dictionary<string, string>
            {
                { inputScope.Keys.Single(), carrierName }
            }
            : inputScope.ToDictionary(kvp => kvp.Key, kvp => $"{carrierName}.{kvp.Key}");

        var body = Rewrite(mapPlan.MapNode.Syntax, lambdaScope);

        if (mapPlan.MapNode is LetDependency letClause)
        {
            var members = new List<AnonymousObjectMemberDeclaratorSyntax>();

            foreach (var kvp in lambdaScope)
                members.Add(
                    AnonymousObjectMemberDeclarator(
                        NameEquals(IdentifierName(kvp.Key)),
                        ParseExpression(kvp.Value)));

            members.Add(
                AnonymousObjectMemberDeclarator(
                    NameEquals(IdentifierName(letClause.BoundName)),
                    body));

            var projection = AnonymousObjectCreationExpression(SeparatedList(members));

            var letLambda =
                SimpleLambdaExpression(
                    Parameter(Identifier(carrierName)),
                    projection);

            var letMapCall =
                InvocationExpression(
                        MemberAccessExpression(
                            SyntaxKind.SimpleMemberAccessExpression,
                            ParenthesizeIfNeeded(inputSyntax),
                            IdentifierName("Map")))
                    .WithArgumentList(
                        ArgumentList(
                            SingletonSeparatedList(
                                Argument(letLambda))));

            var letScope = new Dictionary<string, string>(inputScope)
            {
                [letClause.BoundName] = letClause.BoundName
            };

            return (letMapCall, letScope);
        }

        var mapLambda =
            SimpleLambdaExpression(
                Parameter(Identifier(carrierName)),
                body);

        var mapCall =
            InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        ParenthesizeIfNeeded(inputSyntax),
                        IdentifierName("Map")))
                .WithArgumentList(
                    ArgumentList(
                        SingletonSeparatedList(
                            Argument(mapLambda))));
        return (mapCall, new Dictionary<string, string>(inputScope));
    }

    private static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) RenderZip(ZipPlan zipPlan)
    {
        var (leftSyntax, leftScope) = Render(zipPlan.Left);
        var (rightSyntax, rightScope) = Render(zipPlan.Right);

        var leftParam = leftScope.Count == 1
            ? leftScope.Keys.Single()
            : "left";

        var rightParam = rightScope.Count == 1
            ? rightScope.Keys.Single()
            : "right";

        var leftLambdaScope = leftScope.Count == 1
            ? new Dictionary<string, string>
            {
                { leftScope.Keys.Single(), leftParam }
            }
            : leftScope.ToDictionary(kvp => kvp.Key, kvp => $"{leftParam}.{kvp.Key}");

        var rightLambdaScope = rightScope.Count == 1
            ? new Dictionary<string, string>
            {
                { rightScope.Keys.Single(), rightParam }
            }
            : rightScope.ToDictionary(kvp => kvp.Key, kvp => $"{rightParam}.{kvp.Key}");

        var members = new List<AnonymousObjectMemberDeclaratorSyntax>();

        // keep everything from the left side
        foreach (var kvp in leftLambdaScope)
            members.Add(
                AnonymousObjectMemberDeclarator(
                    NameEquals(IdentifierName(kvp.Key)),
                    ParseExpression(kvp.Value)));

        // only add names from the right side that are not already present
        foreach (var kvp in rightLambdaScope.Where(kvp => !leftScope.ContainsKey(kvp.Key)))
            members.Add(
                AnonymousObjectMemberDeclarator(
                    NameEquals(IdentifierName(kvp.Key)),
                    ParseExpression(kvp.Value)));

        var projection =
            AnonymousObjectCreationExpression(
                SeparatedList(members));

        var zipLambda =
            ParenthesizedLambdaExpression(
                ParameterList(
                    SeparatedList([
                        Parameter(Identifier(leftParam)),
                        Parameter(Identifier(rightParam))
                    ])),
                projection);

        var zipCall =
            InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        ParenthesizeIfNeeded(leftSyntax),
                        IdentifierName("Zip")))
                .WithArgumentList(
                    ArgumentList(
                        SeparatedList([
                            Argument(rightSyntax),
                            Argument(zipLambda)
                        ])));

        var resultScope = new Dictionary<string, string>(leftScope);

        foreach (var key in rightScope.Keys)
            if (!resultScope.ContainsKey(key))
                resultScope[key] = key;

        return (zipCall, resultScope);
    }

    private static ExpressionSyntax Rewrite(ExpressionSyntax syntax, Dictionary<string, string> scope)
    {
        var rewriter = new NameSubstitutionRewriter(scope);
        return (ExpressionSyntax)rewriter.Visit(syntax);
    }

    private static ExpressionSyntax ParenthesizeIfNeeded(ExpressionSyntax syntax) =>
        syntax switch
        {
            IdentifierNameSyntax => syntax,
            InvocationExpressionSyntax => syntax,
            MemberAccessExpressionSyntax => syntax,
            ElementAccessExpressionSyntax => syntax,
            ParenthesizedExpressionSyntax => syntax,
            _ => ParenthesizedExpression(syntax)
        };
}

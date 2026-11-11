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
            Empty => throw new NotImplementedException(),
            MapPlan mapPlan => RenderMap(mapPlan),
            SourcePlan sourcePlan => (
                sourcePlan.Node.Syntax,
                new Dictionary<string, string>
                {
                    { sourcePlan.Node.BoundName, sourcePlan.Node.BoundName }
                }),
            ZipPlan zipPlan => RenderZip(zipPlan),
            WherePlan wherePlan => RenderWhere(wherePlan),
            _ => throw new ArgumentOutOfRangeException(nameof(plan))
        };

    private static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) RenderBind(BindPlan bindPlan)
    {
        var (inputSyntax, inputScope) = Render(bindPlan.Input);
        return RenderBindFromInput(inputSyntax, inputScope, bindPlan.BindNode);
    }


    private static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) RenderMap(MapPlan mapPlan)
    {
        var (inputSyntax, inputScope) = Render(mapPlan.Input);
        return RenderMapFromInput(inputSyntax, inputScope, mapPlan.MapNode);
    }

    private static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) RenderZip(ZipPlan zipPlan)
    {
        if (TryRenderSharedInputZip(zipPlan, out var sharedInputZip))
            return sharedInputZip;

        var (leftSyntax, leftScope) = Render(zipPlan.Left);
        var (rightSyntax, rightScope) = Render(zipPlan.Right);

        return CreateZipExpression(leftSyntax, leftScope, rightSyntax, rightScope);
    }

    private static bool TryRenderSharedInputZip(
        ZipPlan zipPlan,
        out (ExpressionSyntax Syntax, Dictionary<string, string> Scope) result)
    {
        var leaves = FlattenLeaves(zipPlan);

        if (leaves.Count < 2)
        {
            result = default;
            return false;
        }

        var chains = leaves.Select(PeelBinds).ToArray();

        if (chains.Any(static chain => chain.Binds.Count == 0))
        {
            result = default;
            return false;
        }

        var input = chains[0].Input;

        if (chains.Any(chain => !Equals(chain.Input, input)))
        {
            result = default;
            return false;
        }

        var (inputSyntax, inputScope) = Render(input);
        var carrierName = GetCarrierName(inputScope);
        var lambdaScope = CreateLambdaScope(inputScope, carrierName);

        var (zipBody, zipScope) = RenderBoundChain(lambdaScope, inputScope, chains[0].Binds);
        for (var i = 1; i < chains.Length; i++)
        {
            var (branchSyntax, branchScope) = RenderBoundChain(lambdaScope, inputScope, chains[i].Binds);
            (zipBody, zipScope) = CreateZipExpression(zipBody, zipScope, branchSyntax, branchScope);
        }

        var collectionSelector =
            SimpleLambdaExpression(
                Parameter(Identifier(carrierName)),
                zipBody);

        var resultSelector =
            ParenthesizedLambdaExpression(
                ParameterList(
                    SeparatedList([
                        Parameter(Identifier("_")),
                        Parameter(Identifier("__zip"))
                    ])),
                IdentifierName("__zip"));

        var selectManyCall =
            InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        ParenthesizeIfNeeded(inputSyntax),
                        IdentifierName("SelectMany")))
                .WithArgumentList(
                    ArgumentList(
                        SeparatedList([
                            Argument(collectionSelector),
                            Argument(resultSelector)
                        ])));

        result = (selectManyCall, zipScope);
        return true;
    }

    private static List<PlanModel> FlattenLeaves(PlanModel plan)
    {
        var leaves = new List<PlanModel>();
        Visit(plan);
        return leaves;

        void Visit(PlanModel node)
        {
            if (node is ZipPlan zip)
            {
                Visit(zip.Left);
                Visit(zip.Right);
            }
            else
            {
                leaves.Add(node);
            }
        }
    }

    private static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) RenderWhere(WherePlan wherePlan)
    {
        var (inputSyntax, inputScope) = Render(wherePlan.Input);
        var carrierName = GetCarrierName(inputScope);
        var lambdaScope = CreateLambdaScope(inputScope, carrierName);
        var predicate = Rewrite(wherePlan.Node.Syntax, lambdaScope);

        var whereCall =
            InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        ParenthesizeIfNeeded(inputSyntax),
                        IdentifierName("Where")))
                .WithArgumentList(
                    ArgumentList(
                        SingletonSeparatedList(
                            Argument(
                                SimpleLambdaExpression(
                                    Parameter(Identifier(carrierName)),
                                    predicate)))));

        return (whereCall, new Dictionary<string, string>(inputScope));
    }

    private static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) RenderBindFromInput(
        ExpressionSyntax inputSyntax,
        Dictionary<string, string> inputScope,
        FromDependency bindNode)
    {
        var carrierName = GetCarrierName(inputScope);
        var lambdaScope = CreateLambdaScope(inputScope, carrierName);
        var boundName = bindNode.BoundName;

        var boundSyntax = Rewrite(bindNode.Syntax, lambdaScope);
        var projection = CreateAnonymousProjection(lambdaScope, boundName, IdentifierName(boundName));

        var collectionSelector =
            SimpleLambdaExpression(
                Parameter(Identifier(carrierName)),
                boundSyntax);

        var resultSelector =
            ParenthesizedLambdaExpression(
                ParameterList(
                    SeparatedList([
                        Parameter(Identifier(carrierName)),
                        Parameter(Identifier(boundName))
                    ])),
                projection);

        var selectManyCall =
            InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        ParenthesizeIfNeeded(inputSyntax),
                        IdentifierName("SelectMany")))
                .WithArgumentList(
                    ArgumentList(
                        SeparatedList([
                            Argument(collectionSelector),
                            Argument(resultSelector)
                        ])));

        var resultScope = new Dictionary<string, string>(inputScope)
        {
            [bindNode.BoundName] = bindNode.BoundName
        };

        return (selectManyCall, resultScope);
    }

    private static (PlanModel Input, IReadOnlyList<FromDependency> Binds) PeelBinds(PlanModel plan)
    {
        var binds = new List<FromDependency>();
        var current = plan;

        while (current is BindPlan bind)
        {
            binds.Insert(0, bind.BindNode);
            current = bind.Input;
        }

        return (current, binds);
    }

    private static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) RenderBoundChain(
        Dictionary<string, string> lambdaScope,
        Dictionary<string, string> inputScope,
        IReadOnlyList<FromDependency> binds)
    {
        var first = binds[0];
        var firstSyntax = Rewrite(first.Syntax, lambdaScope);
        var firstProjection = CreateAnonymousProjection(lambdaScope, first.BoundName, IdentifierName(first.BoundName));

        var firstMap =
            InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        ParenthesizeIfNeeded(firstSyntax),
                        IdentifierName("Map")))
                .WithArgumentList(
                    ArgumentList(
                        SingletonSeparatedList(
                            Argument(
                                SimpleLambdaExpression(
                                    Parameter(Identifier(first.BoundName)),
                                    firstProjection)))));

        var scope = new Dictionary<string, string>(inputScope)
        {
            [first.BoundName] = first.BoundName
        };

        var syntax = (ExpressionSyntax)firstMap;
        for (var i = 1; i < binds.Count; i++)
            (syntax, scope) = RenderBindFromInput(syntax, scope, binds[i]);

        return (syntax, scope);
    }

    private static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) RenderMapFromInput(
        ExpressionSyntax inputSyntax,
        Dictionary<string, string> inputScope,
        ProjectionDependency mapNode)
    {
        var carrierName = GetCarrierName(inputScope);
        var lambdaScope = CreateLambdaScope(inputScope, carrierName);
        var body = Rewrite(mapNode.Syntax, lambdaScope);

        if (mapNode is LetDependency letClause)
        {
            var projection = CreateAnonymousProjection(lambdaScope, letClause.BoundName, body);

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

    private static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) CreateZipExpression(
        ExpressionSyntax leftSyntax,
        Dictionary<string, string> leftScope,
        ExpressionSyntax rightSyntax,
        Dictionary<string, string> rightScope)
    {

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

    private static string GetCarrierName(Dictionary<string, string> scope) =>
        scope.Count == 1
            ? scope.Keys.Single()
            : "ctx";

    private static Dictionary<string, string> CreateLambdaScope(Dictionary<string, string> inputScope, string carrierName) =>
        inputScope.Count == 1
            ? new Dictionary<string, string>
            {
                { inputScope.Keys.Single(), carrierName }
            }
            : inputScope.ToDictionary(kvp => kvp.Key, kvp => $"{carrierName}.{kvp.Key}");

    private static AnonymousObjectCreationExpressionSyntax CreateAnonymousProjection(
        IReadOnlyDictionary<string, string> scope,
        string extraName,
        ExpressionSyntax extraExpression)
    {
        var members = new List<AnonymousObjectMemberDeclaratorSyntax>();

        foreach (var kvp in scope)
            members.Add(
                AnonymousObjectMemberDeclarator(
                    NameEquals(IdentifierName(kvp.Key)),
                    ParseExpression(kvp.Value)));

        members.Add(
            AnonymousObjectMemberDeclarator(
                NameEquals(IdentifierName(extraName)),
                extraExpression));

        return AnonymousObjectCreationExpression(SeparatedList(members));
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

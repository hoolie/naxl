using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Naxl.Generator;

[Generator]
public sealed class NaxlApplicativeDoGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var doCalls = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is InvocationExpressionSyntax,
                static (ctx, _) => TryParseDoInvocation(ctx))
            .Where(static model => model is not null);

        context.RegisterSourceOutput(doCalls, static (spc, model) =>
        {
            // Validate(model.Dependencies);
            var optimizedDependencies = OptimizeDependencies(model!.Dependencies);
            var plan = BuildSchedule(optimizedDependencies, [], new Empty());

            var (syntaxTree, _) = Render(plan);

            // var code = RenderPlan(plan);
            //
            //
            spc.AddSource(
                $"Naxl.ParsedQuery.{model.Id}.g.cs",
                SourceText.From(syntaxTree.ToFullString(), Encoding.UTF8));
        });
    }

    private static HashSet<string> FindFreeVariables(ClauseDependencies[] dependencies)
    {
        var bound = new HashSet<string>();
        var free = new HashSet<string>();

        foreach (var clause in dependencies)
        {
            var (syntax, name) = clause switch
            {
                FromDependencies from => (from.Syntax, from.BoundName),
                LetDependencies l => (l.Syntax, l.BoundName),
                SelectDependencies select => (select.Syntax, null),
                _ => throw new ArgumentException()
            };
            foreach (var id in GetUsedIdentifiers(syntax).Where(id => !bound.Contains(id))) free.Add(id);
            if (name is not null)
            {
                bound.Add(name);
            }
        }

        return free;
    }

    static HashSet<string> GetUsedIdentifiers(ExpressionSyntax expr)
    {
        return [..expr
            .DescendantNodesAndSelf()
            .OfType<IdentifierNameSyntax>()
            .Where(ShouldIncludeIdentifier)
            .Select(x => x.Identifier.ValueText)];
    }

    static bool ShouldIncludeIdentifier(IdentifierNameSyntax id)
    {
        // Rechter Teil von a.Weight, cheri.Name, cheri.Size -> ausschließen
        return id.Parent is not MemberAccessExpressionSyntax memberAccess ||
               memberAccess.Name != id;
    }


    private static IReadOnlyList<string> Provides(ClauseDependencies depdendency) => depdendency switch
    {
        FromDependencies fromDependencies => [fromDependencies.BoundName],
        LetDependencies letDependencies => [letDependencies.BoundName],
        MergeDependencies mergeDependencies => mergeDependencies.Children.SelectMany(Provides).ToArray(),
        SelectDependencies => [],
        _ => throw new ArgumentOutOfRangeException(nameof(depdendency))
    };

    private static IReadOnlyList<ClauseDependencies> OptimizeDependencies(ClauseDependencies[] dependencies)
    {
        var provider = dependencies.SelectMany(d => Provides(d).Select(boundName => (boundName, d)))
            .ToDictionary(tpl => tpl.boundName, tpl => tpl.d);
        return dependencies.Where(node => node.DependsOn.Count == 1)
                .Select<ClauseDependencies, (ClauseDependencies, ClauseDependencies)>(node =>
                    (provider[node.DependsOn[0]], node)
                )
                .FirstOrDefault(pair => CanMerge(pair.Item1, pair.Item2, dependencies)) switch

            {
                ({ } a, { } b) => OptimizeDependencies(dependencies.Where(x => x != a && x != b).Append(Merge(a, b))
                    .ToArray()),
                _ => dependencies
            };
    }

    private static ClauseDependencies Merge(ClauseDependencies clauseDependencies,
        ClauseDependencies clauseDependencies1)
    {
        return (clauseDependencies, clauseDependencies1) switch
        {
            (MergeDependencies a, MergeDependencies b) => new MergeDependencies(a.Children.Concat(b.Children).ToList(),
                a.DependsOn),
            (MergeDependencies a, var b) => new MergeDependencies([..a.Children, b], a.DependsOn),
            (var a, MergeDependencies b) => new MergeDependencies([a, ..b.Children], a.DependsOn),
            var (a, b) => new MergeDependencies([a, b], a.DependsOn)
        };
    }

    private static string[] GetBoundNames(ClauseDependencies clause) =>
        clause switch
        {
            FromDependencies f => [f.BoundName],
            LetDependencies l => [l.BoundName],
            MergeDependencies m => m.Children.SelectMany(GetBoundNames).ToArray(),
            _ => []
        };

    private static bool CanMerge(
        ClauseDependencies current,
        ClauseDependencies next,
        IReadOnlyList<ClauseDependencies> all)
    {
        var currentNames = GetBoundNames(current);
        if (currentNames.Length == 0)
            return false;

        if (next.DependsOn.Count != 1)
            return false;

        if (!next.DependsOn.All(currentNames.Contains))
            return false;
        return all.Where(x => x != next).Where(x => DependsOnAny(x, currentNames)).All(dep =>
            TransitiveDependencies(all, dep).Intersect(GetBoundNames(next)).Any());
    }

    private static bool DependsOn(ClauseDependencies dep, string boundName) => dep.DependsOn.Contains(boundName);

    private static bool DependsOnAny(ClauseDependencies dep, IReadOnlyList<string> boundNames) =>
        dep.DependsOn.Any(boundNames.Contains);


    private static IReadOnlyList<ClauseDependencies> FindProviders(IReadOnlyList<ClauseDependencies> deps,
        string boundName) =>
        deps.Where(x => Provides(x).Contains(boundName)).ToArray();

    private static IEnumerable<string> TransitiveDependencies(IReadOnlyList<ClauseDependencies> deps,
        ClauseDependencies dep) =>
        dep.DependsOn.Concat(dep.DependsOn.SelectMany(depName =>
            FindProviders(deps, depName).SelectMany(x => TransitiveDependencies(deps, x))));

    private static IEnumerable<(ClauseDependencies Current, ClauseDependencies Next)> FindMergeablePairs(
        IReadOnlyList<ClauseDependencies> all)
    {
        return all.SelectMany(a => all.Where(b => a != b).Select(b => (a, b)))
            .Where(pair => CanMerge(pair.a, pair.b, all));
    }

    private static DoModel? TryParseDoInvocation(GeneratorSyntaxContext context)
    {

                
        if (context.Node is not InvocationExpressionSyntax invocation)
            return null;

        var symbolInfo = ModelExtensions.GetSymbolInfo(context.SemanticModel, invocation);
        var method = symbolInfo.Symbol as IMethodSymbol
                     ?? symbolInfo.CandidateSymbols.OfType<IMethodSymbol>().FirstOrDefault();

        if (method is null)
            return null;

        if (method.Name != "Do")
            return null;

        if (method.ContainingType.ToDisplayString() != "Naxl.Core.Naxl")
            return null;

        if (invocation.ArgumentList.Arguments.Count != 1)
            return null;

        if (invocation.ArgumentList.Arguments[0].Expression is not ParenthesizedLambdaExpressionSyntax lambda)
            return null;

        if (lambda.ParameterList.Parameters.Count != 0)
            return null;

        if (lambda.Body is not QueryExpressionSyntax querySyntax)
            return null;

        var parsedQuery = TryParseQuery(querySyntax);
        if (parsedQuery is null)
            return null;

        var dependencies = BuildDependencies(parsedQuery, context.SemanticModel);
        if (dependencies is null)
            return null;

        var freeVariables = FindFreeVariables(dependencies.ToArray());
        var resultTypeName =
            method.TypeArguments.Length == 1
                ? method.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                : "global::System.Object";

        return new DoModel(
            CreateStableId(invocation),
            dependencies.ToArray());
    }

    private static ParsedClause[]? TryParseQuery(QueryExpressionSyntax query)
    {
        if (query.Body.SelectOrGroup is not SelectClauseSyntax selectClause)
            return null;


        ParsedClause?[] parsed =
        [
            new ParsedFromClause(
                query.FromClause.Identifier.ValueText,
                query.FromClause),

            ..query.Body.Clauses.Select(clause =>
                clause switch
                {
                    FromClauseSyntax fromClause =>
                        (ParsedClause)new ParsedFromClause(
                            fromClause.Identifier.ValueText,
                            fromClause),

                    LetClauseSyntax letClause =>
                        new ParsedLetClause(
                            letClause.Identifier.ValueText,
                            letClause),


                    // todo: yield warning
                    _ => null
                }),
            new ParsedSelectClause(
                selectClause)
        ];


        if (parsed.Any(x => x is null))
            return null;

        return (query.Body.Continuation is not null ? null : parsed)!;
    }

    private static List<ClauseDependencies>? BuildDependencies(
        ParsedClause[] parsedQuery,
        SemanticModel semanticModel)
    {
        var boundSymbols = new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default);

        var dependencies = new List<ClauseDependencies>();


        foreach (var clause in parsedQuery)
            switch (clause)
            {
                case ParsedFromClause fromClause:
                {
                    var dependsOn = FindReferencedBoundSymbols(
                            fromClause.Syntax.Expression,
                            semanticModel,
                            boundSymbols)
                        .Select(symbol => boundSymbols[symbol])
                        .Distinct()
                        .ToArray();

                    var declared = ModelExtensions.GetDeclaredSymbol(semanticModel, fromClause.Syntax);
                    if (declared is null)
                        return null;

                    dependencies.Add(new FromDependencies(
                        fromClause.Identifier,
                        fromClause.Syntax.Expression,
                        dependsOn));

                    boundSymbols[declared] = fromClause.Identifier;
                    break;
                }

                case ParsedLetClause letClause:
                {
                    var dependsOn = FindReferencedBoundSymbols(
                            letClause.Syntax.Expression,
                            semanticModel,
                            boundSymbols)
                        .Select(symbol => boundSymbols[symbol])
                        .Distinct()
                        .ToArray();

                    var declared = ModelExtensions.GetDeclaredSymbol(semanticModel, letClause.Syntax);
                    if (declared is null)
                        return null;

                    dependencies.Add(new LetDependencies(
                        letClause.Identifier,
                        letClause.Syntax.Expression,
                        dependsOn));

                    boundSymbols[declared] = letClause.Identifier;
                    break;
                }
                case ParsedSelectClause selectClause:
                {
                    var dependsOn = FindReferencedBoundSymbols(
                            selectClause.Syntax.Expression,
                            semanticModel,
                            boundSymbols)
                        .Select(symbol => boundSymbols[symbol])
                        .Distinct()
                        .ToArray();

                    dependencies.Add(new SelectDependencies(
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
            var symbolInfo = ModelExtensions.GetSymbolInfo(semanticModel, identifier);
            var symbol = symbolInfo.Symbol ?? symbolInfo.CandidateSymbols.FirstOrDefault();
            if (symbol is null)
                continue;

            if (previouslyBoundSymbols.TryGetValue(symbol, out var boundSymbol)) found[symbol] = boundSymbol;
        }

        return found.Keys.ToArray();
    }

    private static string CreateStableId(InvocationExpressionSyntax invocation)
    {
        var span = invocation.Span;
        return $"{span.Start}_{span.Length}";
    }

    private static Plan BuildSchedule(
        IReadOnlyList<ClauseDependencies> remaining,
        IReadOnlyList<ClauseDependencies> available,
        Plan existingPlan
    )
    {
        if (remaining.Count == 0)
            return existingPlan;

        // find all items with exactly one dependency
        // merge them
        // recurse with new input 


        var resolved = available.SelectMany(GetBoundNames).ToArray();

        var ready = remaining
            .Where(n => n.DependsOn.All(resolved.Contains))
            .ToList();

        if (ready.Count == 0)
            throw new InvalidOperationException("Cycle detected");

        // Gruppiere ready-Knoten:
        // - unabhängige Sources/Teilpläne => Zip
        // - Projektionen, die auf neue Werte zugreifen, eher später
        var batch = ChooseMaxParallelBatch(ready);

        var batchPlan = ZipAll(batch.Select(n => BuildAtomic(n, existingPlan)).ToArray());

        var newAvailable = available.Union(batch).ToList();
        var newRemaining = remaining.Except(batch).ToList();

        return BuildSchedule(newRemaining, newAvailable, batchPlan);
    }

    private static Plan ZipAll(IReadOnlyList<Plan> plans)
    {
        if (plans.Count == 0)
            throw new ArgumentException("Mindestens ein Plan ist nötig.");

        if (plans.Count == 1)
            return plans[0];

        if (plans.Count == 2)
            return new ZipPlan(plans[0], plans[1]);

        var mid = plans.Count / 2;

        var left = ZipAll(plans.Take(mid).ToArray());
        var right = ZipAll(plans.Skip(mid).ToArray());

        return new ZipPlan(left, right);
    }


    private static Plan BuildAtomic(ClauseDependencies node, Plan currentPlan) =>
        node switch
        {
            FromDependencies { DependsOn.Count: 0 } from => new SourcePlan(from),
            FromDependencies from => new BindPlan(currentPlan, from),
            LetDependencies let => new MapPlan(currentPlan, let),
            SelectDependencies select => new MapPlan(currentPlan, select),
            MergeDependencies merged => BuildSchedule(merged.Children, [], currentPlan),

            _ => throw new ArgumentOutOfRangeException(nameof(node), node, null)
        };


    private static IReadOnlyList<ClauseDependencies> ChooseMaxParallelBatch(IReadOnlyList<ClauseDependencies> ready)
    {
        var effectful = ready.Where(IsEffectful).ToList();
        return effectful.Count > 0 ? effectful : ready.Take(1).ToList();
    }

    private static bool IsEffectful(ClauseDependencies arg) => arg is FromDependencies or MergeDependencies;


    private static (ExpressionSyntax Syntax, Dictionary<string, string> Scope) Render(Plan plan) =>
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
        var resultScope = new Dictionary<string, string>();
        foreach (var key in inputScope.Keys)
            resultScope[key] = key;
        if (mapPlan.MapNode is LetDependencies letClause) resultScope[letClause.BoundName] = letClause.BoundName;
        return (mapCall, new Dictionary<string, string>(resultScope));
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

        foreach (var kvp in leftLambdaScope)
            members.Add(
                AnonymousObjectMemberDeclarator(
                    NameEquals(IdentifierName(kvp.Key)),
                    ParseExpression(kvp.Value)));

        foreach (var kvp in rightLambdaScope)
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
                    SeparatedList(new[]
                    {
                        Parameter(Identifier(leftParam)),
                        Parameter(Identifier(rightParam))
                    })),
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

        var resultScope = new Dictionary<string, string>();
        foreach (var key in leftScope.Keys)
            resultScope[key] = key;

        foreach (var key in rightScope.Keys)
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


    private sealed class NameSubstitutionRewriter : CSharpSyntaxRewriter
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
                return ParseExpression(replacement).WithTriviaFrom(node);

            return node;
        }
    }

    private sealed record DoModel(
        string Id,
        ClauseDependencies[] Dependencies);

    private abstract record ParsedClause;

    private sealed record ParsedFromClause(
        string Identifier,
        FromClauseSyntax Syntax) : ParsedClause;

    private sealed record ParsedLetClause(
        string Identifier,
        LetClauseSyntax Syntax) : ParsedClause;

    private sealed record ParsedSelectClause(
        SelectClauseSyntax Syntax) : ParsedClause;

    private abstract record ClauseDependencies(
        IReadOnlyList<string> DependsOn);

    private sealed record FromDependencies(
        string BoundName,
        ExpressionSyntax Syntax,
        IReadOnlyList<string> DependsOn)
        : ClauseDependencies(DependsOn);

    private abstract record ProjectionDependencies(ExpressionSyntax Syntax, IReadOnlyList<string> DependsOn)
        : ClauseDependencies(DependsOn);

    private sealed record LetDependencies(
        string BoundName,
        ExpressionSyntax Syntax,
        IReadOnlyList<string> DependsOn)
        : ProjectionDependencies(Syntax, DependsOn);

    private sealed record SelectDependencies(
        ExpressionSyntax Syntax,
        IReadOnlyList<string> DependsOn)
        : ProjectionDependencies(Syntax, DependsOn);


    private sealed record MergeDependencies(
        IReadOnlyList<ClauseDependencies> Children,
        IReadOnlyList<string> DependsOn) : ClauseDependencies(DependsOn);


    private abstract record PlanNode;

    private sealed record ZipFromNode(
        string BoundName,
        string SourceExpression,
        IReadOnlyList<PlanNode> Continuation)
        : PlanNode;

    private sealed record BindFromNode(
        string BoundName,
        string SourceExpression,
        IReadOnlyList<string> DependsOn,
        IReadOnlyList<PlanNode> Continuation)
        : PlanNode;

    private sealed record LetNode(
        string BoundName,
        string Expression,
        IReadOnlyList<string> DependsOn,
        IReadOnlyList<PlanNode> Continuation)
        : PlanNode;

    private sealed record SelectNode(
        ExpressionSyntax Expression,
        IReadOnlyList<string> DependsOn)
        : PlanNode;


    private abstract record Plan;

    private sealed record Empty : Plan;

    private sealed record SourcePlan(FromDependencies Node) : Plan;

    private sealed record MapPlan(Plan Input, ProjectionDependencies MapNode) : Plan;

    private sealed record BindPlan(Plan Input, FromDependencies BindNode) : Plan;

    private sealed record ZipPlan(Plan Left, Plan Right) : Plan;


    private sealed record RenderState(
        IReadOnlyList<string> Names,
        string CurrentCode);
}
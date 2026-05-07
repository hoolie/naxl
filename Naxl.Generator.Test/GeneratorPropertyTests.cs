#pragma warning disable NUnit1027

using System.Collections.Immutable;
using FsCheck;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using PropertyAttribute = FsCheck.NUnit.PropertyAttribute;
using Random = System.Random;

namespace Naxl.Generator.Test;

public class GeneratorPropertyTests
{
    [Property(MaxTest = 50)]
    public Property Parsed_Dependencies_Match_The_Query_Model(NonNegativeInt seed)
    {
        var model = QueryModel.Create(seed.Item);
        var parsed = ParseDependencies(model.Source);

        var matches = parsed.Count == model.Clauses.Count &&
                      parsed.Zip(model.Clauses, ClauseMatches).All(x => x);

        return matches.ToProperty().Collect(model.QueryText);
    }

    [Property(MaxTest = 50)]
    public Property Optimize_Preserves_Bound_Names_For_Parsed_Queries(NonNegativeInt seed)
    {
        var model = QueryModel.Create(seed.Item);
        var parsed = ParseDependencies(model.Source);
        var optimized = ClauseDependencies.Optimize(parsed.ToArray());

        var originalNames = GetBoundNames(parsed);
        var optimizedNames = GetBoundNames(optimized);

        return originalNames.SetEquals(optimizedNames)
            .ToProperty()
            .Collect(model.QueryText);
    }

    [Property(MaxTest = 25)]
    public Property Parsed_Queries_Render_To_A_Compilable_Fetch_Expression(NonNegativeInt seed)
    {
        var model = QueryModel.Create(seed.Item);
        var parsed = ParseDependencies(model.Source);
        var optimized = ClauseDependencies.Optimize(parsed.ToArray());
        var plan = Plan.Build(optimized, [], new Empty()) switch
        {
            Success<PlanModel, ImmutableList<GenerationError>> success => success.Value,
            Failure<PlanModel, ImmutableList<GenerationError>> failure => throw new InvalidOperationException(
                model.QueryText + Environment.NewLine + Environment.NewLine +
                "Parsed:" + Environment.NewLine +
                string.Join(Environment.NewLine, parsed.Select(DescribeDependency)) + Environment.NewLine + Environment.NewLine +
                "Optimized:" + Environment.NewLine +
                string.Join(Environment.NewLine, optimized.Select(DescribeDependency)) + Environment.NewLine + Environment.NewLine +
                "Planner error:" + Environment.NewLine +
                string.Join(Environment.NewLine, failure.Error.Select(error => error.Message))),
            _ => throw new InvalidOperationException("Unknown plan result.")
        };

        var (syntax, _) = Plan.Render(plan);

        var diagnostics = CompileRenderedExpression(syntax.NormalizeWhitespace().ToFullString());
        var hasErrors = diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
        if (hasErrors)
            throw new InvalidOperationException(
                model.QueryText + Environment.NewLine + Environment.NewLine +
                syntax.NormalizeWhitespace().ToFullString() + Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine, diagnostics.Select(d => d.ToString())));

        return (!hasErrors)
            .ToProperty()
            .Collect(model.QueryText + Environment.NewLine + string.Join(Environment.NewLine, diagnostics));
    }

    private static bool ClauseMatches(ClauseDependencyModel actual, ClauseSpec expected)
    {
        if (actual.GetType() != expected.Kind)
            return false;

        var actualDeps = new HashSet<string>(actual.DependsOn);
        var expectedDeps = new HashSet<string>(expected.DependsOn);
        if (!actualDeps.SetEquals(expectedDeps))
            return false;

        return (actual, expected.BoundName) switch
        {
            (FromDependency from, { } name) => from.BoundName == name,
            (LetDependency let, { } name) => let.BoundName == name,
            (SelectDependency, null) => true,
            _ => false
        };
    }

    private static IReadOnlyList<ClauseDependencyModel> ParseDependencies(string source)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var syntaxTree = CSharpSyntaxTree.ParseText(source, parseOptions);
        var compilation = CSharpCompilation.Create(
            assemblyName: "GeneratorPropertyTests",
            syntaxTrees: [syntaxTree],
            references: GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var sourceErrors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        if (sourceErrors.Length > 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, sourceErrors.Select(d => d.ToString())));

        var semanticModel = compilation.GetSemanticModel(syntaxTree);
        var query = syntaxTree.GetRoot().DescendantNodes().OfType<QueryExpressionSyntax>().Single();
        var clauses = QuerySyntaxClauses.FromQueryExpressionSyntax(query);
        if (clauses is null)
            throw new InvalidOperationException("Failed to parse generated query syntax.");

        return ClauseDependencies.FromQuerySyntaxClauses(clauses, semanticModel) switch
        {
            Success<ImmutableList<ClauseDependencyModel>, ImmutableList<GenerationError>> success => success.Value,
            Failure<ImmutableList<ClauseDependencyModel>, ImmutableList<GenerationError>> failure => throw new InvalidOperationException(string.Join(Environment.NewLine, failure.Error.Select(error => error.Message))),
            _ => throw new InvalidOperationException("Unknown parse result.")
        };
    }

    private static ImmutableArray<Diagnostic> CompileRenderedExpression(string renderedExpression)
    {
        var source = $$"""
        using Naxl.Core;

        public sealed record PokemonDto(string Name, int Weight);
        public sealed record BerryDto(string Name, int Size);
        public sealed record GetPokemon(string Name) : IRequest<PokemonDto>;
        public sealed record GetBerry(string Name) : IRequest<BerryDto>;

        public static class Program
        {
            public static Fetch<PokemonDto> pokemon(string name) => Fetch.Request(new GetPokemon(name));
            public static Fetch<BerryDto> berry(string name) => Fetch.Request(new GetBerry(name));

            public static Fetch<string> Rendered(string pokeName) => {{renderedExpression}};
        }
        """;

        var compilation = CSharpCompilation.Create(
            assemblyName: "RenderedGeneratorPropertyTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview))],
            references: GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        return compilation.GetDiagnostics();
    }

    private static HashSet<string> GetBoundNames(IEnumerable<ClauseDependencyModel> dependencies)
    {
        var result = new HashSet<string>();
        foreach (var dependency in dependencies)
        {
            foreach (var name in ClauseDependency.GetBoundNames(dependency))
                result.Add(name);
        }

        return result;
    }

    private static string DescribeDependency(ClauseDependencyModel dependency)
    {
        var name = dependency switch
        {
            FromDependency from => from.BoundName,
            LetDependency let => let.BoundName,
            SelectDependency => "select",
            MergeDependency merge => "merge(" + string.Join(",", merge.Children.SelectMany(ClauseDependency.GetBoundNames)) + ")",
            _ => "?"
        };

        return $"{dependency.GetType().Name} {name} -> [{string.Join(",", dependency.DependsOn)}]";
    }

    private static MetadataReference[] GetMetadataReferences()
    {
        var tpa = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));

        var naxlCore = MetadataReference.CreateFromFile(typeof(Naxl.Core.Naxl).Assembly.Location);

        return tpa
            .Append(naxlCore)
            .GroupBy(r => ((PortableExecutableReference)r).FilePath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToArray();
    }

    private sealed record ClauseSpec(Type Kind, string? BoundName, IReadOnlyList<string> DependsOn, string Text);

    private enum ValueKind
    {
        Pokemon,
        Berry,
        String,
        Int
    }

    private sealed record BoundValue(string Name, ValueKind Kind);

    private sealed record QueryModel(string Source, string QueryText, IReadOnlyList<ClauseSpec> Clauses)
    {
        public static QueryModel Create(int seed)
        {
            var random = new Random(seed);
            var clauses = new List<ClauseSpec>();
            var values = new List<BoundValue>();
            var queryLines = new List<string>();

            clauses.Add(new ClauseSpec(typeof(FromDependency), "p0", Array.Empty<string>(), "from p0 in pokemon(pokeName)"));
            values.Add(new BoundValue("p0", ValueKind.Pokemon));
            queryLines.Add("from p0 in pokemon(pokeName)");

            var count = 4 + seed % 4;
            for (var i = 1; i < count; i++)
            {
                var choice = random.Next(4);
                switch (choice)
                {
                    case 0:
                    {
                        var argument = CreateStringExpression(random, values);
                        var name = $"p{i}";
                        var text = $"from {name} in pokemon({argument.Text})";
                        clauses.Add(new ClauseSpec(typeof(FromDependency), name, argument.DependsOn, text));
                        values.Add(new BoundValue(name, ValueKind.Pokemon));
                        queryLines.Add(text);
                        break;
                    }
                    case 1:
                    {
                        var argument = CreateStringExpression(random, values);
                        var name = $"b{i}";
                        var text = $"from {name} in berry({argument.Text})";
                        clauses.Add(new ClauseSpec(typeof(FromDependency), name, argument.DependsOn, text));
                        values.Add(new BoundValue(name, ValueKind.Berry));
                        queryLines.Add(text);
                        break;
                    }
                    case 2:
                    {
                        var expression = CreateStringExpression(random, values);
                        var name = $"s{i}";
                        var text = $"let {name} = {expression.Text}";
                        clauses.Add(new ClauseSpec(typeof(LetDependency), name, expression.DependsOn, text));
                        values.Add(new BoundValue(name, ValueKind.String));
                        queryLines.Add(text);
                        break;
                    }
                    default:
                    {
                        var expression = CreateIntExpression(random, values);
                        var name = $"n{i}";
                        var text = $"let {name} = {expression.Text}";
                        clauses.Add(new ClauseSpec(typeof(LetDependency), name, expression.DependsOn, text));
                        values.Add(new BoundValue(name, ValueKind.Int));
                        queryLines.Add(text);
                        break;
                    }
                }
            }

            var selectExpression = CreateSelectableStringExpression(random, values);
            var selectText = $"select {selectExpression.Text}";
            clauses.Add(new ClauseSpec(typeof(SelectDependency), null, selectExpression.DependsOn, selectText));
            queryLines.Add(selectText);

            var queryText = string.Join(Environment.NewLine + "        ", queryLines);
            var source = $$"""
            using Naxl.Core;

            public sealed record PokemonDto(string Name, int Weight);
            public sealed record BerryDto(string Name, int Size);
            public sealed record GetPokemon(string Name) : IRequest<PokemonDto>;
            public sealed record GetBerry(string Name) : IRequest<BerryDto>;

            public static class Program
            {
                public static Fetch<PokemonDto> pokemon(string name) => Fetch.Request(new GetPokemon(name));
                public static Fetch<BerryDto> berry(string name) => Fetch.Request(new GetBerry(name));

                public static Fetch<string> Query(string pokeName) =>
                    Naxl.Core.Naxl.Do(pokeName, _ =>
                        {{queryText}});
            }
            """;

            return new QueryModel(source, queryText, clauses);
        }

        private static GeneratedExpression CreateSelectableStringExpression(Random random, IReadOnlyList<BoundValue> values)
        {
            var stringCapable = values
                .Where(v => v.Kind is ValueKind.Pokemon or ValueKind.Berry or ValueKind.String)
                .ToList();

            if (stringCapable.Count == 0)
                return new GeneratedExpression("pokeName", Array.Empty<string>());

            return CreateStringExpression(random, values);
        }

        private static GeneratedExpression CreateStringExpression(Random random, IReadOnlyList<BoundValue> values)
        {
            if (values.Count == 0 || random.Next(4) == 0)
                return new GeneratedExpression("pokeName", Array.Empty<string>());

            var candidates = values
                .Where(v => v.Kind is ValueKind.Pokemon or ValueKind.Berry or ValueKind.String)
                .ToList();

            if (candidates.Count == 0)
                return new GeneratedExpression("pokeName", Array.Empty<string>());

            if (candidates.Count == 1 || random.Next(3) != 0)
                return CreateSimpleStringExpression(random, candidates);

            var left = CreateSimpleStringExpression(random, candidates);
            var right = CreateSimpleStringExpression(random, candidates);
            return new GeneratedExpression(
                $"{left.Text} + \"-\" + {right.Text}",
                left.DependsOn.Concat(right.DependsOn).Distinct().ToArray());
        }

        private static GeneratedExpression CreateSimpleStringExpression(Random random, IReadOnlyList<BoundValue> candidates)
        {
            var chosen = candidates[random.Next(candidates.Count)];
            return chosen.Kind switch
            {
                ValueKind.Pokemon or ValueKind.Berry => new GeneratedExpression($"{chosen.Name}.Name", [chosen.Name]),
                ValueKind.String => new GeneratedExpression(chosen.Name, [chosen.Name]),
                _ => throw new InvalidOperationException("Unexpected string candidate.")
            };
        }

        private static GeneratedExpression CreateIntExpression(Random random, IReadOnlyList<BoundValue> values)
        {
            var candidates = values
                .Where(v => v.Kind is ValueKind.Pokemon or ValueKind.Berry or ValueKind.Int)
                .ToList();

            if (candidates.Count == 0)
                return new GeneratedExpression("0", Array.Empty<string>());

            if (candidates.Count == 1 || random.Next(3) != 0)
                return CreateSimpleIntExpression(random, candidates);

            var left = CreateSimpleIntExpression(random, candidates);
            var right = CreateSimpleIntExpression(random, candidates);
            return new GeneratedExpression(
                $"{left.Text} + {right.Text}",
                left.DependsOn.Concat(right.DependsOn).Distinct().ToArray());
        }

        private static GeneratedExpression CreateSimpleIntExpression(Random random, IReadOnlyList<BoundValue> candidates)
        {
            var chosen = candidates[random.Next(candidates.Count)];
            return chosen.Kind switch
            {
                ValueKind.Pokemon => new GeneratedExpression($"{chosen.Name}.Weight", [chosen.Name]),
                ValueKind.Berry => new GeneratedExpression($"{chosen.Name}.Size", [chosen.Name]),
                ValueKind.Int => new GeneratedExpression(chosen.Name, [chosen.Name]),
                _ => throw new InvalidOperationException("Unexpected int candidate.")
            };
        }
    }

    private sealed record GeneratedExpression(string Text, IReadOnlyList<string> DependsOn);
}

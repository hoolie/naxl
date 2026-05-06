#pragma warning disable NUnit1027

using System.Collections.Immutable;
using System.Reflection;
using FsCheck;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Naxl.Core;
using PropertyAttribute = FsCheck.NUnit.PropertyAttribute;
using Random = System.Random;

namespace Naxl.Generator.Test;

public class GeneratorSemanticPropertyTests
{
    [Property(MaxTest = 20)]
    public Property Optimized_random_queries_compile(NonNegativeInt seed)
    {
        var model = QueryModel.Create(seed.Item);
        var compiled = CompileModel(model, seed.Item);

        return compiled.CompilationDiagnostics.All(d => d.Severity != DiagnosticSeverity.Error)
            .ToProperty()
            .Collect(model.QueryText);
    }

    [Property(MaxTest = 20)]
    public Property Optimized_random_queries_match_original_result(NonNegativeInt seed)
    {
        var model = QueryModel.Create(seed.Item);
        var compiled = CompileModel(model, seed.Item);

        var original = compiled.Invoke("Original", "pikachu");
        var optimized = compiled.Invoke("Optimized", "pikachu");
        var originalHandler = new CountingRequestBatchHandler();
        var optimizedHandler = new CountingRequestBatchHandler();

        var originalResult = Naxl.Core.Runner.Execute(original, originalHandler).GetAwaiter().GetResult();
        var optimizedResult = Naxl.Core.Runner.Execute(optimized, optimizedHandler).GetAwaiter().GetResult();

        return (optimizedResult == originalResult)
            .ToProperty()
            .Collect(model.QueryText);
    }

    [Property(MaxTest = 20)]
    public Property Optimized_random_queries_use_same_or_fewer_roundtrips(NonNegativeInt seed)
    {
        var model = QueryModel.Create(seed.Item);
        var compiled = CompileModel(model, seed.Item);

        var original = compiled.Invoke("Original", "pikachu");
        var optimized = compiled.Invoke("Optimized", "pikachu");
        var originalHandler = new CountingRequestBatchHandler();
        var optimizedHandler = new CountingRequestBatchHandler();

        Naxl.Core.Runner.Execute(original, originalHandler).GetAwaiter().GetResult();
        Naxl.Core.Runner.Execute(optimized, optimizedHandler).GetAwaiter().GetResult();

        return (optimizedHandler.RoundTrips <= originalHandler.RoundTrips)
            .ToProperty()
            .Collect(model.QueryText);
    }

    private static CompiledQueryModel CompileModel(QueryModel model, int seed)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var originalSyntaxTree = CSharpSyntaxTree.ParseText(model.OriginalSource, parseOptions);
        var sourceCompilation = CSharpCompilation.Create(
            assemblyName: $"GeneratorSemanticSource_{seed}",
            syntaxTrees: [originalSyntaxTree],
            references: GeneratorSemanticTestSupport.GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var sourceErrors = sourceCompilation.GetDiagnostics().Where(GeneratorSemanticTestSupport.IsError).ToArray();
        if (sourceErrors.Length > 0)
            throw new InvalidOperationException(
                model.QueryText + Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine, sourceErrors.Select(d => d.ToString())));

        var semanticModel = sourceCompilation.GetSemanticModel(originalSyntaxTree);
        var optimizedExpression = GeneratorSemanticTestSupport.BuildOptimizedExpression(originalSyntaxTree, semanticModel, "Original");

        var finalSource = $$"""
        using Naxl.Core;
        using Naxl.Generator.Test;

        namespace Naxl.Generator.Test;

        public static class {{model.TypeName}}
        {
            public static Fetch<string> Original(string pokeName) =>
                {{model.QueryText}};

            public static Fetch<string> Optimized(string pokeName) =>
                {{optimizedExpression}};
        }
        """;

        var finalCompilation = CSharpCompilation.Create(
            assemblyName: $"GeneratorSemanticFinal_{seed}_{Guid.NewGuid():N}",
            syntaxTrees: [CSharpSyntaxTree.ParseText(finalSource, parseOptions)],
            references: GeneratorSemanticTestSupport.GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var diagnostics = finalCompilation.GetDiagnostics();
        var assembly = GeneratorSemanticTestSupport.CompileAssembly(finalSource, $"GeneratorSemanticFinal_{seed}_{Guid.NewGuid():N}");
        return new CompiledQueryModel(assembly, model.TypeName, diagnostics);
    }

    private sealed record CompiledQueryModel(
        Assembly Assembly,
        string TypeName,
        ImmutableArray<Diagnostic> CompilationDiagnostics)
    {
        public Fetch<string> Invoke(string methodName, string pokeName)
        {
            var method = Assembly.GetType($"Naxl.Generator.Test.{TypeName}")!
                .GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!;
            return (Fetch<string>)method.Invoke(null, [pokeName])!;
        }
    }

    private sealed record QueryModel(string TypeName, string OriginalSource, string QueryText)
    {
        public static QueryModel Create(int seed)
        {
            var random = new Random(seed);
            var values = new List<BoundValue>
            {
                new("pokemonDto0", ValueKind.Pokemon)
            };
            var clauses = new List<string>
            {
                "from pokemonDto0 in IntegrationQueries.pokemon(pokeName)"
            };

            var count = 3 + seed % 4;
            for (var i = 1; i < count; i++)
            {
                switch (random.Next(4))
                {
                    case 0:
                    {
                        var expr = CreateStringExpression(random, values);
                        var name = $"pokemonDto{i}";
                        clauses.Add($"from {name} in IntegrationQueries.pokemon({expr.Text})");
                        values.Add(new BoundValue(name, ValueKind.Pokemon));
                        break;
                    }
                    case 1:
                    {
                        var expr = CreateStringExpression(random, values);
                        var name = $"berryDto{i}";
                        clauses.Add($"from {name} in IntegrationQueries.berry({expr.Text})");
                        values.Add(new BoundValue(name, ValueKind.Berry));
                        break;
                    }
                    case 2:
                    {
                        var expr = CreateStringExpression(random, values);
                        var name = $"text{i}";
                        clauses.Add($"let {name} = {expr.Text}");
                        values.Add(new BoundValue(name, ValueKind.String));
                        break;
                    }
                    default:
                    {
                        var expr = CreateIntExpression(random, values);
                        var name = $"number{i}";
                        clauses.Add($"let {name} = {expr.Text}");
                        values.Add(new BoundValue(name, ValueKind.Int));
                        break;
                    }
                }
            }

            clauses.Add($"select {CreateFinalStringExpression(random, values).Text}");

            var queryText = string.Join(Environment.NewLine + "                ", clauses);
            var typeName = $"DynamicQueries_{seed}";
            var source = $$"""
            using Naxl.Core;
            using Naxl.Generator.Test;

            namespace Naxl.Generator.Test;

            public static class {{typeName}}
            {
                public static Fetch<string> Original(string pokeName) =>
                    {{queryText}};
            }
            """;

            return new QueryModel(typeName, source, queryText);
        }

        private static GeneratedExpression CreateFinalStringExpression(Random random, IReadOnlyList<BoundValue> values)
        {
            var left = CreateStringExpression(random, values);
            if (random.Next(2) == 0)
                return left;

            var right = random.Next(2) == 0
                ? CreateStringExpression(random, values)
                : CreateIntExpression(random, values);

            return new GeneratedExpression($"{left.Text} + \":\" + {right.Text}");
        }

        private static GeneratedExpression CreateStringExpression(Random random, IReadOnlyList<BoundValue> values)
        {
            if (values.Count == 0 || random.Next(5) == 0)
                return new GeneratedExpression("pokeName");

            var candidates = values
                .Where(v => v.Kind is ValueKind.Pokemon or ValueKind.Berry or ValueKind.String)
                .ToList();

            if (candidates.Count == 0)
                return new GeneratedExpression("pokeName");

            if (candidates.Count == 1 || random.Next(3) != 0)
                return CreateSimpleStringExpression(random, candidates);

            var left = CreateSimpleStringExpression(random, candidates);
            var right = CreateSimpleStringExpression(random, candidates);
            return new GeneratedExpression($"{left.Text} + \"-\" + {right.Text}");
        }

        private static GeneratedExpression CreateSimpleStringExpression(Random random, IReadOnlyList<BoundValue> candidates)
        {
            var chosen = candidates[random.Next(candidates.Count)];
            return chosen.Kind switch
            {
                ValueKind.Pokemon or ValueKind.Berry => new GeneratedExpression($"{chosen.Name}.Name"),
                ValueKind.String => new GeneratedExpression(chosen.Name),
                _ => throw new InvalidOperationException("Unexpected string candidate.")
            };
        }

        private static GeneratedExpression CreateIntExpression(Random random, IReadOnlyList<BoundValue> values)
        {
            var candidates = values
                .Where(v => v.Kind is ValueKind.Pokemon or ValueKind.Berry or ValueKind.Int)
                .ToList();

            if (candidates.Count == 0)
                return new GeneratedExpression("0");

            if (candidates.Count == 1 || random.Next(3) != 0)
                return CreateSimpleIntExpression(random, candidates);

            var left = CreateSimpleIntExpression(random, candidates);
            var right = CreateSimpleIntExpression(random, candidates);
            return new GeneratedExpression($"{left.Text} + {right.Text}");
        }

        private static GeneratedExpression CreateSimpleIntExpression(Random random, IReadOnlyList<BoundValue> candidates)
        {
            var chosen = candidates[random.Next(candidates.Count)];
            return chosen.Kind switch
            {
                ValueKind.Pokemon => new GeneratedExpression($"{chosen.Name}.Weight"),
                ValueKind.Berry => new GeneratedExpression($"{chosen.Name}.Size"),
                ValueKind.Int => new GeneratedExpression(chosen.Name),
                _ => throw new InvalidOperationException("Unexpected int candidate.")
            };
        }
    }

    private sealed record GeneratedExpression(string Text);

    private sealed record BoundValue(string Name, ValueKind Kind);

    private enum ValueKind
    {
        Pokemon,
        Berry,
        String,
        Int
    }
}

using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Naxl.Core;

namespace Naxl.Generator.Test;

public class GeneratorIntegrationTests
{
    private static readonly Lazy<CompiledSample> Sample = new(BuildSample);

    [Test]
    public void Optimized_output_compiles_for_sample_queries()
    {
        var sample = Sample.Value;

        Assert.That(sample.CompilationDiagnostics.Where(GeneratorSemanticTestSupport.IsError), Is.Empty);
        Assert.That(sample.OptimizedMethodCount, Is.EqualTo(3));
    }

    [TestCase(nameof(IntegrationQueries.OriginalIndependent), "OptimizedIndependent")]
    [TestCase(nameof(IntegrationQueries.OriginalDependent), "OptimizedDependent")]
    [TestCase(nameof(IntegrationQueries.OriginalSharedPrefix), "OptimizedSharedPrefix")]
    public async Task Optimized_program_matches_original_result(string originalMethod, string optimizedMethod)
    {
        var sample = Sample.Value;

        var original = InvokeOriginal(originalMethod, "pikachu");
        var optimized = sample.Invoke(optimizedMethod, "pikachu");

        var originalHandler = new CountingRequestBatchHandler();
        var optimizedHandler = new CountingRequestBatchHandler();

        var originalResult = await Runner.Execute(original, originalHandler);
        var optimizedResult = await Runner.Execute(optimized, optimizedHandler);

        Assert.That(optimizedResult, Is.EqualTo(originalResult));
    }

    [TestCase(nameof(IntegrationQueries.OriginalIndependent), "OptimizedIndependent")]
    [TestCase(nameof(IntegrationQueries.OriginalDependent), "OptimizedDependent")]
    [TestCase(nameof(IntegrationQueries.OriginalSharedPrefix), "OptimizedSharedPrefix")]
    public async Task Optimized_program_makes_same_or_fewer_roundtrips(string originalMethod, string optimizedMethod)
    {
        var sample = Sample.Value;

        var original = InvokeOriginal(originalMethod, "pikachu");
        var optimized = sample.Invoke(optimizedMethod, "pikachu");

        var originalHandler = new CountingRequestBatchHandler();
        var optimizedHandler = new CountingRequestBatchHandler();

        await Runner.Execute(original, originalHandler);
        await Runner.Execute(optimized, optimizedHandler);

        Assert.That(optimizedHandler.RoundTrips, Is.LessThanOrEqualTo(originalHandler.RoundTrips));
    }

    private static Fetch<string> InvokeOriginal(string methodName, string pokeName)
    {
        var method = typeof(IntegrationQueries).GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!;
        return (Fetch<string>)method.Invoke(null, [pokeName])!;
    }

    private static CompiledSample BuildSample()
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var sourceSyntaxTree = CSharpSyntaxTree.ParseText(OriginalQuerySource, parseOptions);
        var sourceCompilation = CSharpCompilation.Create(
            assemblyName: "GeneratorIntegrationSource",
            syntaxTrees: [sourceSyntaxTree],
            references: GeneratorSemanticTestSupport.GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var sourceDiagnostics = sourceCompilation.GetDiagnostics().Where(GeneratorSemanticTestSupport.IsError).ToArray();
        Assert.That(sourceDiagnostics, Is.Empty);

        var semanticModel = sourceCompilation.GetSemanticModel(sourceSyntaxTree);
        var optimizedIndependent = GeneratorSemanticTestSupport.BuildOptimizedExpression(sourceSyntaxTree, semanticModel, nameof(IntegrationQueries.OriginalIndependent));
        var optimizedDependent = GeneratorSemanticTestSupport.BuildOptimizedExpression(sourceSyntaxTree, semanticModel, nameof(IntegrationQueries.OriginalDependent));
        var optimizedSharedPrefix = GeneratorSemanticTestSupport.BuildOptimizedExpression(sourceSyntaxTree, semanticModel, nameof(IntegrationQueries.OriginalSharedPrefix));

        var optimizedSource = $$"""
        using Naxl.Core;
        using Naxl.Generator.Test;

        namespace Naxl.Generator.Test;

        public static class CompiledOptimizedQueries
        {
            public static Fetch<string> OptimizedIndependent(string pokeName) =>
                {{optimizedIndependent}};

            public static Fetch<string> OptimizedDependent(string pokeName) =>
                {{optimizedDependent}};

            public static Fetch<string> OptimizedSharedPrefix(string pokeName) =>
                {{optimizedSharedPrefix}};
        }
        """;

        var optimizedCompilation = CSharpCompilation.Create(
            assemblyName: "GeneratorIntegrationSample",
            syntaxTrees: [CSharpSyntaxTree.ParseText(optimizedSource, parseOptions)],
            references: GeneratorSemanticTestSupport.GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var compilationDiagnostics = optimizedCompilation.GetDiagnostics();
        var assembly = GeneratorSemanticTestSupport.CompileAssembly(optimizedSource, "GeneratorIntegrationSample");
        return new CompiledSample(assembly, compilationDiagnostics, 3);
    }

    [Test]
    public void Optimized_shared_prefix_query_does_not_duplicate_the_shared_fetch_prefix()
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var sourceSyntaxTree = CSharpSyntaxTree.ParseText(OriginalQuerySource, parseOptions);
        var sourceCompilation = CSharpCompilation.Create(
            assemblyName: "GeneratorIntegrationPrefixCheck",
            syntaxTrees: [sourceSyntaxTree],
            references: GeneratorSemanticTestSupport.GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var semanticModel = sourceCompilation.GetSemanticModel(sourceSyntaxTree);
        var optimizedSharedPrefix = GeneratorSemanticTestSupport.BuildOptimizedExpression(sourceSyntaxTree, semanticModel, nameof(IntegrationQueries.OriginalSharedPrefix));

        Assert.That(CountOccurrences(optimizedSharedPrefix, "IntegrationQueries.pokemon(pokeName)"), Is.EqualTo(1), optimizedSharedPrefix);
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;

        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    private sealed record CompiledSample(
        Assembly Assembly,
        ImmutableArray<Diagnostic> CompilationDiagnostics,
        int OptimizedMethodCount)
    {
        public Fetch<string> Invoke(string methodName, string pokeName)
        {
            var method = Assembly.GetType("Naxl.Generator.Test.CompiledOptimizedQueries")!
                .GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!;
            return (Fetch<string>)method.Invoke(null, [pokeName])!;
        }
    }

    private const string OriginalQuerySource = """
        using Naxl.Core;
        using Naxl.Generator.Test;

        namespace Naxl.Generator.Test;

        public static class IntegrationQuerySource
        {
            public static Fetch<string> OriginalIndependent(string pokeName) =>
                from pokemonDto in IntegrationQueries.pokemon(pokeName)
                from berryDto in IntegrationQueries.berry("cheri")
                let summary = pokemonDto.Name + ":" + berryDto.Name
                select summary;

            public static Fetch<string> OriginalDependent(string pokeName) =>
                from pokemonDto in IntegrationQueries.pokemon(pokeName)
                let berryName = pokemonDto.Name + "-berry"
                from berryDto in IntegrationQueries.berry(berryName)
                select pokemonDto.Name + ":" + berryDto.Name;

            public static Fetch<string> OriginalSharedPrefix(string pokeName) =>
                from pokemonDto in IntegrationQueries.pokemon(pokeName)
                from berryDto in IntegrationQueries.berry(pokemonDto.Name)
                from berryDto2 in IntegrationQueries.berry(pokemonDto.Name + "-alt")
                select pokemonDto.Name + ":" + berryDto.Name + ":" + berryDto2.Name;
        }
        """;
}

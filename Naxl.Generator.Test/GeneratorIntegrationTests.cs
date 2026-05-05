using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Naxl.Core;

namespace Naxl.Generator.Test;

public class GeneratorIntegrationTests
{
    private static readonly Lazy<CompiledSample> Sample = new(BuildSample);

    [Test]
    public void Optimized_output_compiles_for_sample_queries()
    {
        var sample = Sample.Value;

        Assert.That(sample.CompilationDiagnostics.Where(IsError), Is.Empty);
        Assert.That(sample.OptimizedMethodCount, Is.EqualTo(2));
    }

    [TestCase(nameof(IntegrationQueries.OriginalIndependent), "OptimizedIndependent")]
    [TestCase(nameof(IntegrationQueries.OriginalDependent), "OptimizedDependent")]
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
            references: GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var sourceDiagnostics = sourceCompilation.GetDiagnostics().Where(IsError).ToArray();
        Assert.That(sourceDiagnostics, Is.Empty);

        var semanticModel = sourceCompilation.GetSemanticModel(sourceSyntaxTree);
        var optimizedIndependent = BuildOptimizedExpression(sourceSyntaxTree, semanticModel, nameof(IntegrationQueries.OriginalIndependent));
        var optimizedDependent = BuildOptimizedExpression(sourceSyntaxTree, semanticModel, nameof(IntegrationQueries.OriginalDependent));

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
        }
        """;

        var optimizedCompilation = CSharpCompilation.Create(
            assemblyName: "GeneratorIntegrationSample",
            syntaxTrees: [CSharpSyntaxTree.ParseText(optimizedSource, parseOptions)],
            references: GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var compilationDiagnostics = optimizedCompilation.GetDiagnostics();

        using var stream = new MemoryStream();
        var emitResult = optimizedCompilation.Emit(stream);
        var emitErrors = compilationDiagnostics.Concat(emitResult.Diagnostics).Where(IsError).ToArray();
        Assert.That(emitErrors, Is.Empty);

        var assembly = Assembly.Load(stream.ToArray());
        return new CompiledSample(assembly, compilationDiagnostics, 2);
    }

    private static string BuildOptimizedExpression(
        SyntaxTree syntaxTree,
        SemanticModel semanticModel,
        string methodName)
    {
        var method = syntaxTree.GetRoot().DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Single(node => node.Identifier.ValueText == methodName);

        var query = method.ExpressionBody?.Expression as QueryExpressionSyntax;
        if (query is null)
            throw new InvalidOperationException($"Method '{methodName}' does not contain a query expression body.");

        var clauses = QuerySyntaxClauses.FromQueryExpressionSyntax(query)
            ?? throw new InvalidOperationException($"Could not parse query clauses for '{methodName}'.");

        var dependencies = Parse.FromQuerySyntaxClauses(clauses, semanticModel)
            ?? throw new InvalidOperationException($"Could not parse dependencies for '{methodName}'.");

        var optimized = ClauseDependencies.Optimize(dependencies.ToArray());
        var plan = Plan.Build(optimized, [], new Empty());
        var (expression, _) = Plan.Render(plan);
        return expression.NormalizeWhitespace().ToFullString();
    }

    private static MetadataReference[] GetMetadataReferences()
    {
        var tpa = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));

        var naxlCore = MetadataReference.CreateFromFile(typeof(Naxl.Core.Naxl).Assembly.Location);
        var testAssembly = MetadataReference.CreateFromFile(typeof(IntegrationQueries).Assembly.Location);

        return tpa
            .Append(naxlCore)
            .Append(testAssembly)
            .GroupBy(r => ((PortableExecutableReference)r).FilePath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToArray();
    }

    private static bool IsError(Diagnostic diagnostic) => diagnostic.Severity == DiagnosticSeverity.Error;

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
        }
        """;

    private sealed class CountingRequestBatchHandler : IRequestBatchHandler
    {
        public int RoundTrips { get; private set; }

        public Task ExecuteBatchAsync(
            IReadOnlyList<IRequest> requests,
            IRuntime runtime,
            CancellationToken cancellationToken = default)
        {
            RoundTrips++;

            foreach (var request in requests)
            {
                cancellationToken.ThrowIfCancellationRequested();
                runtime.Add(request, CreateResponse(request));
            }

            return Task.CompletedTask;
        }

        private static object CreateResponse(IRequest request) => request switch
        {
            IntegrationGetPokemon pokemon => new IntegrationPokemonDto(pokemon.Name.ToUpperInvariant(), pokemon.Name.Length),
            IntegrationGetBerry berry => new IntegrationBerryDto(berry.Name.ToLowerInvariant(), berry.Name.Length * 10),
            _ => throw new InvalidOperationException($"Unknown request type '{request.GetType().Name}'.")
        };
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
}

public sealed record IntegrationPokemonDto(string Name, int Weight);
public sealed record IntegrationBerryDto(string Name, int Size);
public sealed record IntegrationGetPokemon(string Name) : IRequest<IntegrationPokemonDto>;
public sealed record IntegrationGetBerry(string Name) : IRequest<IntegrationBerryDto>;

public static class IntegrationQueries
{
    public static Fetch<IntegrationPokemonDto> pokemon(string name) => Fetch.Request(new IntegrationGetPokemon(name));
    public static Fetch<IntegrationBerryDto> berry(string name) => Fetch.Request(new IntegrationGetBerry(name));

    public static Fetch<string> OriginalIndependent(string pokeName) =>
        from pokemonDto in pokemon(pokeName)
        from berryDto in berry("cheri")
        let summary = pokemonDto.Name + ":" + berryDto.Name
        select summary;

    public static Fetch<string> OriginalDependent(string pokeName) =>
        from pokemonDto in pokemon(pokeName)
        let berryName = pokemonDto.Name + "-berry"
        from berryDto in berry(berryName)
        select pokemonDto.Name + ":" + berryDto.Name;
}

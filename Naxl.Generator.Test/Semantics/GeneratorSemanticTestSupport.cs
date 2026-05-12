using System.IO;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Naxl.Core;

namespace Naxl.Generator.Test;

internal static class GeneratorSemanticTestSupport
{
    public static MetadataReference[] GetMetadataReferences()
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

    public static bool IsError(Diagnostic diagnostic) => diagnostic.Severity == DiagnosticSeverity.Error;

    public static string BuildOptimizedExpression(SyntaxTree syntaxTree, SemanticModel semanticModel, string methodName)
    {
        var method = syntaxTree.GetRoot().DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Single(node => node.Identifier.ValueText == methodName);

        var query = method.ExpressionBody?.Expression as QueryExpressionSyntax;
        if (query is null)
            throw new InvalidOperationException($"Method '{methodName}' does not contain a query expression body.");

        var clauses = QuerySyntaxClauses.FromQueryExpressionSyntax(query)
            ?? throw new InvalidOperationException($"Could not parse query clauses for '{methodName}'.");

        var dependencies = ClauseDependencies.FromQuerySyntaxClauses(clauses, semanticModel) switch
        {
            Success<System.Collections.Immutable.ImmutableList<ClauseDependencyModel>, System.Collections.Immutable.ImmutableList<GenerationError>> success => success.Value,
            Failure<System.Collections.Immutable.ImmutableList<ClauseDependencyModel>, System.Collections.Immutable.ImmutableList<GenerationError>> failure => throw new InvalidOperationException(string.Join(Environment.NewLine, failure.Error.Select(error => error.Message))),
            _ => throw new InvalidOperationException($"Could not parse dependencies for '{methodName}'.")
        };

        var optimized = ClauseDependencies.Optimize(dependencies.ToArray());
        var plan = Plan.Build(optimized, [], new Empty()) switch
        {
            Success<PlanModel, System.Collections.Immutable.ImmutableList<GenerationError>> success => success.Value,
            Failure<PlanModel, System.Collections.Immutable.ImmutableList<GenerationError>> failure => throw new InvalidOperationException(string.Join(Environment.NewLine, failure.Error.Select(error => error.Message))),
            _ => throw new InvalidOperationException("Unknown plan result.")
        };
        var (expression, _) = Plan.Render(plan);
        return expression.NormalizeWhitespace().ToFullString();
    }

    public static Assembly CompileAssembly(string source, string assemblyName)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var compilation = CSharpCompilation.Create(
            assemblyName: assemblyName,
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, parseOptions)],
            references: GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var diagnostics = compilation.GetDiagnostics();
        using var stream = new MemoryStream();
        var emitResult = compilation.Emit(stream);
        var errors = diagnostics.Concat(emitResult.Diagnostics).Where(IsError).ToArray();
        if (errors.Length > 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors.Select(d => d.ToString())));

        return Assembly.Load(stream.ToArray());
    }
}

internal sealed class CountingRequestBatchHandler : IRequestBatchHandler
{
    public int RoundTrips { get; private set; }

    public Task ExecuteBatchAsync(
        IReadOnlyList<IRequest> requests,
        IRequestCompletionSink completionSink,
        CancellationToken cancellationToken = default)
    {
        RoundTrips++;

        foreach (var request in requests)
        {
            cancellationToken.ThrowIfCancellationRequested();
            completionSink.Succeed(request, CreateResponse(request));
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

    public static Fetch<string> OriginalSharedPrefix(string pokeName) =>
        from pokemonDto in pokemon(pokeName)
        from berryDto in berry(pokemonDto.Name)
        from berryDto2 in berry(pokemonDto.Name + "-alt")
        select pokemonDto.Name + ":" + berryDto.Name + ":" + berryDto2.Name;
}

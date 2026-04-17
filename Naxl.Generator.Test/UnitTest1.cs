using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;
using Naxl.Core;

namespace Naxl.Generator.Test;

public class GeneratorTests
{
    [Test]
    public void TestMyGenerator()
    {
        var generator = new NaxlApplicativeDoGenerator();
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);

        var syntaxTree = CSharpSyntaxTree.ParseText(
            SampleSourceCodeString,
            parseOptions,
            cancellationToken: TestContext.CurrentContext.CancellationToken);

        var compilation = CSharpCompilation.Create(
            assemblyName: "DynamicTests",
            syntaxTrees: new[] { syntaxTree },
            references: GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.ConsoleApplication));

        var diagnostics = compilation.GetDiagnostics();
        foreach (var d in diagnostics)
            TestContext.WriteLine(d.ToString());

        Assert.That(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: new ISourceGenerator[] { generator.AsSourceGenerator() },
            parseOptions: parseOptions);

        driver = driver.RunGeneratorsAndUpdateCompilation(
            compilation,
            out var outputCompilation,
            out var generatorDiagnostics,
            TestContext.CurrentContext.CancellationToken);

        var runResult = driver.GetRunResult();

        foreach (var result in runResult.Results)
        foreach (var generated in result.GeneratedSources)
        {
            TestContext.WriteLine(generated.HintName);
            TestContext.WriteLine(generated.SourceText.ToString());
        }

        Assert.That(generatorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        Assert.That(runResult.Results[0].GeneratedSources.Length, Is.GreaterThan(0));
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

    private const string SampleSourceCodeString =
        """
        using System;
        using System.Collections.Generic;
        using System.Threading;
        using System.Threading.Tasks;
        using Naxl.Core;
        public sealed record PokemonDto(string Name, int Weight, Fetch<SpeciesDto> Species);
        public sealed record BerryDto(string Name, int Size);
        public sealed record SpeciesDto(
        string EvolvesFrom) ;
        
        public sealed record GetPokemon(string Name) : IRequest<PokemonDto>;
        public sealed record GetBerry(string Name) : IRequest<BerryDto>;

        public sealed class RequestHandler : IRequestBatchHandler
        {
            public Task ExecuteBatchAsync(
                IReadOnlyList<IRequest> requests,
                IRuntime runtime,
                CancellationToken cancellationToken = default)
                => Task.CompletedTask;
        }

        internal class Program
        {
            public static Fetch<PokemonDto> pokemon(string name) =>
                           Fetch.Request(new GetPokemon(name));
        
            public static Fetch<BerryDto> berry(string name) =>
                           Fetch.Request(new GetBerry(name));
            [Optimize]
            public static Fetch<string> GetText(string pokeA, string pokeB) => from a in pokemon(pokeA)
                from b in pokemon(pokeB)
                let totalWeight = a.Weight + b.Weight
                from cheri in berry("cheri")
                select $"pokemons weighs {totalWeight}; berry {cheri.Name} has size {cheri.Size}";
                
            public static async Task Main(string[] args)
            {
               

               var pokeA = "pikachu";
               var pokeB = "snorlax";
        

                var result = await Runner.Execute(GetText(pokeA,pokeB), new RequestHandler());
                Console.WriteLine(result);
            }
        }
        """;
}
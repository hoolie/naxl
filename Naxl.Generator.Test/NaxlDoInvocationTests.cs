using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Naxl.Generator.Test;

public class NaxlDoInvocationTests
{
    [Test]
    public void Signature_creation_accepts_ten_captured_arguments()
    {
        var source = """
            using Naxl.Core;

            namespace Naxl.Generator.Test;

            public static partial class SampleQueries
            {
                public static Fetch<string> Query(
                    string a1,
                    string a2,
                    string a3,
                    string a4,
                    string a5,
                    string a6,
                    string a7,
                    string a8,
                    string a9,
                    string a10) =>
                    Naxl.Core.Naxl.Do(a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, (p1, p2, p3, p4, p5, p6, p7, p8, p9, p10) =>
                        from left in Fetch.Done(p1 + p10)
                        from right in Fetch.Done(p5 + p6)
                        select left + right);
            }
            """;

        var model = CreateInvocationModel(source);
        var result = NaxlDoInvocationSignatures.Create(model);

        Assert.That(result, Is.TypeOf<Success<NaxlDoInvocationSignature, ImmutableList<GenerationError>>>());

        var success = (Success<NaxlDoInvocationSignature, ImmutableList<GenerationError>>)result;
        Assert.That(
            success.Value.InterceptorParameters,
            Is.EqualTo("string a1, string a2, string a3, string a4, string a5, string a6, string a7, string a8, string a9, string a10, Func<string, string, string, string, string, string, string, string, string, string, Fetch<string>> _expr"));
    }

    [Test]
    public void Generator_reports_diagnostic_for_more_than_ten_captured_arguments()
    {
        var source = """
            using Naxl.Core;

            namespace Naxl.Generator.Test;

            public static partial class SampleQueries
            {
                public static Fetch<string> Query(
                    string a1,
                    string a2,
                    string a3,
                    string a4,
                    string a5,
                    string a6,
                    string a7,
                    string a8,
                    string a9,
                    string a10,
                    string a11) =>
                    Naxl.Core.Naxl.Do(a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, a11, (p1, p2, p3, p4, p5, p6, p7, p8, p9, p10, p11) =>
                        from left in Fetch.Done(p1 + p11)
                        select left);
            }
            """;

        var result = RunGenerator(source);
        var diagnostic = result.Diagnostics.First(d => d.Id == "NAXL001" && d.GetMessage().Contains("supports at most 10 captured arguments", StringComparison.Ordinal));

        Assert.That(diagnostic.GetMessage(), Does.Contain("supports at most 10 captured arguments"));
    }

    private static NaxlDoInvocationModel CreateInvocationModel(string source)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var syntaxTree = CSharpSyntaxTree.ParseText(SourceText.From(source), parseOptions);
        var compilation = CSharpCompilation.Create(
            assemblyName: $"GeneratorInvocationModel_{Guid.NewGuid():N}",
            syntaxTrees: [syntaxTree],
            references: GeneratorSemanticTestSupport.GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var semanticModel = compilation.GetSemanticModel(syntaxTree);

        var invocation = syntaxTree.GetRoot().DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Single(node => node.ToString().StartsWith("Naxl.Core.Naxl.Do(", StringComparison.Ordinal));
        var lambda = (LambdaExpressionSyntax)invocation.ArgumentList.Arguments.Last().Expression;
        var query = (QueryExpressionSyntax)lambda.Body;
        var clauses = QuerySyntaxClauses.FromQueryExpressionSyntax(query)!;
        var dependencies = ClauseDependencies.FromQuerySyntaxClauses(clauses, semanticModel) switch
        {
            Success<ImmutableList<ClauseDependencyModel>, ImmutableList<GenerationError>> success => success.Value,
            Failure<ImmutableList<ClauseDependencyModel>, ImmutableList<GenerationError>> failure => throw new InvalidOperationException(string.Join(Environment.NewLine, failure.Error.Select(error => error.Message))),
            _ => throw new InvalidOperationException("Could not create invocation model.")
        };

        var containingType = semanticModel.GetDeclaredSymbol(
            syntaxTree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>().Single())!;

        return new NaxlDoInvocationModel(
            invocation,
            lambda,
            dependencies.ToArray(),
            containingType,
            null,
            semanticModel);
    }

    private static (ImmutableArray<Diagnostic> Diagnostics, string[] GeneratedSources) RunGenerator(string source)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var syntaxTree = CSharpSyntaxTree.ParseText(SourceText.From(source), parseOptions);
        var compilation = CSharpCompilation.Create(
            assemblyName: $"GeneratorInvocationTests_{Guid.NewGuid():N}",
            syntaxTrees: [syntaxTree],
            references: GeneratorSemanticTestSupport.GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var generator = new NaxlApplicativeDoGenerator();
        GeneratorDriver driver = CSharpGeneratorDriver.Create([generator.AsSourceGenerator()], parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);
        var runResult = driver.GetRunResult();

        var generatedSources = runResult
            .Results
            .SelectMany(static result => result.GeneratedSources)
            .Select(static sourceResult => sourceResult.SourceText.ToString())
            .ToArray();

        var allDiagnostics = ImmutableArray.CreateRange(diagnostics.Concat(runResult.Results.SelectMany(static result => result.Diagnostics)));
        return (allDiagnostics, generatedSources);
    }
}

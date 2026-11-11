using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Naxl.Generator.Test;

public class NaxlOptimizeTests
{
    [Test]
    public void Optimize_generates_optimized_method_and_intercepts_call_sites()
    {
        var (diagnostics, generatedSources) = RunGenerator(SampleSource);

        Assert.That(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);

        var generated = string.Join("\n", generatedSources);
        Assert.That(generated, Does.Contain("Query_Optimized"));
        Assert.That(generated, Does.Contain("InterceptsLocation"));
        Assert.That(generated, Does.Contain("public static partial class SampleQueries"));
    }

    [Test]
    public void Optimize_output_compiles_with_interceptors_enabled()
    {
        var errors = RunGeneratorAndCompile(SampleSource);

        Assert.That(errors, Is.Empty, string.Join("\n", errors));
    }

    [Test]
    public void Optimize_supports_private_static_methods()
    {
        var source = """
            using Naxl.Core;

            namespace Naxl.Generator.Test.Sample;

            public static partial class PrivateQueries
            {
                [Naxl.Core.Optimize]
                private static Fetch<string> Inner(string a) =>
                    from x in Fetch.Done(a)
                    select x;

                [Naxl.Core.Optimize]
                public static Fetch<string> Outer(string a) =>
                    from i in Inner(a)
                    from y in Fetch.Done(a)
                    select i + y;
            }
            """;

        var errors = RunGeneratorAndCompile(source);

        Assert.That(errors, Is.Empty, string.Join("\n", errors));
    }

    [Test]
    public void Optimize_redirects_calls_to_annotated_methods_transitively()
    {
        var source = """
            using Naxl.Core;

            namespace Naxl.Generator.Test.Sample;

            public static partial class TransitiveQueries
            {
                [Naxl.Core.Optimize]
                public static Fetch<string> Inner(string a) =>
                    from x in Fetch.Done(a)
                    select x + "!";

                [Naxl.Core.Optimize]
                public static Fetch<string> Outer(string a) =>
                    from inner in Inner(a)
                    from y in Fetch.Done(a)
                    select inner + y;
            }
            """;

        var (diagnostics, generatedSources) = RunGenerator(source);

        Assert.That(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);

        var outerSource = generatedSources.Single(s => s.Contains("Outer_Optimized"));
        Assert.That(outerSource, Does.Contain("Inner_Optimized("));
    }

    [Test]
    public void Optimize_reports_diagnostic_for_non_query_body()
    {
        var source = """
            using Naxl.Core;

            namespace Naxl.Generator.Test.Sample;

            public static partial class BadQueries
            {
                [Naxl.Core.Optimize]
                public static Fetch<string> Query(string a) => Fetch.Done(a);
            }
            """;

        var (diagnostics, _) = RunGenerator(source);

        Assert.That(
            diagnostics.Any(d => d.Id == "NAXL004" && d.GetMessage().Contains("expression body", StringComparison.Ordinal)),
            Is.True);
    }

    [Test]
    public void Optimize_reports_diagnostic_for_non_partial_containing_type()
    {
        var source = """
            using Naxl.Core;

            namespace Naxl.Generator.Test.Sample;

            public static class NonPartialQueries
            {
                [Naxl.Core.Optimize]
                public static Fetch<string> Query(string a) =>
                    from left in Fetch.Done(a)
                    select left;
            }
            """;

        var (diagnostics, _) = RunGenerator(source);

        Assert.That(
            diagnostics.Any(d => d.Id == "NAXL004" && d.GetMessage().Contains("partial", StringComparison.Ordinal)),
            Is.True);
    }

    [Test]
    public void Optimize_ignores_same_named_non_annotated_methods()
    {
        var source = """
            using Naxl.Core;

            namespace Naxl.Generator.Test.Sample;

            public static class Plain
            {
                public static Fetch<string> Query(string a) =>
                    from x in Fetch.Done(a)
                    select x;
            }

            public static partial class MixedQueries
            {
                [Naxl.Core.Optimize]
                public static Fetch<string> Query(string a) =>
                    from x in Fetch.Done(a)
                    select x;

                public static Fetch<string> CallAnnotated(string a) => Query(a);
                public static Fetch<string> CallPlain(string a) => Plain.Query(a);
            }
            """;

        var (diagnostics, generatedSources) = RunGenerator(source);

        Assert.That(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);

        var optimized = generatedSources.Single(s => s.Contains("Query_Optimized"));
        Assert.That(CountOccurrences(optimized, "[global::System.Runtime.CompilerServices.InterceptsLocation("), Is.EqualTo(1));
    }

    private const string SampleSource = """
        using Naxl.Core;

        namespace Naxl.Generator.Test.Sample;

        public static partial class SampleQueries
        {
            [Naxl.Core.Optimize]
            public static Fetch<string> Query(string a, string b) =>
                from left in Fetch.Done(a)
                from right in Fetch.Done(b)
                select left + right;

            public static Fetch<string> Caller(string a, string b) => Query(a, b);
        }
        """;

    private static int CountOccurrences(string haystack, string needle)
    {
        var count = 0;
        var index = 0;
        while ((index = haystack.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }

        return count;
    }

    private static CSharpParseOptions CreateParseOptions() =>
        new CSharpParseOptions(LanguageVersion.Preview)
            .WithFeatures(
            [
                new KeyValuePair<string, string>(
                    "InterceptorsPreviewNamespaces",
                    "Naxl.Generator.Test.Sample"),
                new KeyValuePair<string, string>(
                    "InterceptorsNamespaces",
                    "Naxl.Generator.Test.Sample")
            ]);

    private static (ImmutableArray<Diagnostic> Diagnostics, string[] GeneratedSources) RunGenerator(string source)
    {
        var (compilation, parseOptions) = CreateCompilation(source);

        var generator = new NaxlApplicativeDoGenerator();
        GeneratorDriver driver = CSharpGeneratorDriver.Create([generator.AsSourceGenerator()], parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);
        var runResult = driver.GetRunResult();

        var generatedSources = runResult
            .Results
            .SelectMany(static result => result.GeneratedSources)
            .Select(static sourceResult => sourceResult.SourceText.ToString())
            .ToArray();

        var allDiagnostics = ImmutableArray.CreateRange(
            diagnostics.Concat(runResult.Results.SelectMany(static result => result.Diagnostics)));
        return (allDiagnostics, generatedSources);
    }

    private static string[] RunGeneratorAndCompile(string source)
    {
        var (compilation, parseOptions) = CreateCompilation(source);

        var generator = new NaxlApplicativeDoGenerator();
        GeneratorDriver driver = CSharpGeneratorDriver.Create([generator.AsSourceGenerator()], parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updatedCompilation, out _);

        return updatedCompilation.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .Select(static d => d.ToString())
            .ToArray();
    }

    private static (CSharpCompilation Compilation, CSharpParseOptions ParseOptions) CreateCompilation(string source)
    {
        var parseOptions = CreateParseOptions();
        var syntaxTree = CSharpSyntaxTree.ParseText(SourceText.From(source), parseOptions);
        var compilation = CSharpCompilation.Create(
            assemblyName: $"NaxlOptimizeTests_{Guid.NewGuid():N}",
            syntaxTrees: [syntaxTree],
            references: GeneratorSemanticTestSupport.GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        return (compilation, parseOptions);
    }
}

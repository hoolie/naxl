using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Naxl.Generator.Test;

public class WhereTests
{
    [Test]
    public void Where_clause_parses_into_where_dependency()
    {
        var dependencies = ParseDependencies(QuerySource("""
            from p in First(a)
            where p.Length > 0
            select p
            """));

        Assert.That(dependencies.OfType<WhereDependency>(), Has.Exactly(1).Items);

        var where = dependencies.OfType<WhereDependency>().Single();
        Assert.That(where.DependsOn, Is.EquivalentTo(new[] { "p" }));
    }

    [Test]
    public void Segments_split_at_where_and_bind_post_where_root_after_barrier()
    {
        var dependencies = new ClauseDependencyModel[]
        {
            new FromDependency("p", IdentifierName("p"), []),
            new WhereDependency(IdentifierName("p"), ["p"]),
            new FromDependency("q", IdentifierName("q"), []),
            new SelectDependency(IdentifierName("p"), ["p", "q"])
        };

        var segments = QuerySegments.Split(dependencies);

        Assert.That(segments, Has.Count.EqualTo(2));
        Assert.That(segments[0].Clauses, Has.Count.EqualTo(1));
        Assert.That(segments[0].Where, Is.Not.Null);
        Assert.That(segments[1].Clauses, Has.Count.EqualTo(2));
        Assert.That(segments[1].Where, Is.Null);

        var result = PlanSegments.Build(segments);
        Assert.That(result, Is.TypeOf<Success<PlanModel, ImmutableList<GenerationError>>>());

        var map = (MapPlan)((Success<PlanModel, ImmutableList<GenerationError>>)result).Value;
        var bind = (BindPlan)map.Input;

        Assert.That(bind.BindNode.BoundName, Is.EqualTo("q"));
        Assert.That(bind.Input, Is.TypeOf<WherePlan>());
        Assert.That(((WherePlan)bind.Input).Input, Is.TypeOf<SourcePlan>());
    }

    [Test]
    public void Generator_emits_where_and_binds_post_where_fetch_after_it()
    {
        var (errors, generatedSources) = RunGeneratorAndCompile(QuerySource("""
            from p in First(a)
            where p.Length > 0
            from q in Second(a + "!")
            select p + q
            """));

        Assert.That(errors, Is.Empty, string.Join("\n", errors));

        var generated = generatedSources.Single(s => s.Contains("Query_Optimized"));
        Assert.That(generated, Does.Contain(".Where("));
        Assert.That(
            generated.IndexOf(".Where(", StringComparison.Ordinal),
            Is.LessThan(generated.IndexOf("Second(", StringComparison.Ordinal)));
    }

    [Test]
    public void Generator_binds_where_barrier_once_for_multiple_post_where_roots()
    {
        var (errors, generatedSources) = RunGeneratorAndCompile(QuerySource("""
            from p in First(a)
            where p.Length > 0
            from q in Second(a)
            from r in Third(a)
            select p + q + r
            """));

        Assert.That(errors, Is.Empty, string.Join("\n", errors));

        var generated = generatedSources.Single(s => s.Contains("Query_Optimized"));
        Assert.That(CountOccurrences(generated, ".Where("), Is.EqualTo(1));
        Assert.That(CountOccurrences(generated, "First(a)"), Is.EqualTo(1));
    }

    private static string QuerySource(string query) => $$"""
        using System;
        using Naxl.Core;
        using Naxl.Core.Utils;

        namespace WhereTest.Sample;

        public readonly struct Opt<T>
        {
            public Fetch<Option<T>> Value { get; }
            public Opt(Fetch<Option<T>> value) => Value = value;
        }

        public static class OptExtensions
        {
            public static Opt<B> Map<A, B>(this Opt<A> source, Func<A, B> map) =>
                new(source.Value.Map(option => option.Map(map)));

            public static Opt<B> Select<A, B>(this Opt<A> source, Func<A, B> select) => source.Map(select);

            public static Opt<A> Where<A>(this Opt<A> source, Func<A, bool> predicate) =>
                new(source.Value.Map(option => option is Some<A> some && predicate(some.Value)
                    ? Option.Some(some.Value)
                    : Option.None<A>()));

            public static Opt<C> Zip<A, B, C>(this Opt<A> left, Opt<B> right, Func<A, B, C> zip) =>
                new(left.Value.Zip(right.Value, (lo, ro) =>
                    lo is Some<A> a && ro is Some<B> b ? Option.Some(zip(a.Value, b.Value)) : Option.None<C>()));

            public static Opt<C> SelectMany<A, B, C>(this Opt<A> source, Func<A, Opt<B>> bind, Func<A, B, C> merge) =>
                new(source.Value.Bind(a =>
                    a is Some<A> some
                        ? bind(some.Value).Value.Map(b => b is Some<B> bs ? Option.Some(merge(some.Value, bs.Value)) : Option.None<C>())
                        : Fetch.Done(Option.None<C>())));
        }

        public static partial class SampleQueries
        {
            private static Opt<string> First(string value) => new(Fetch.Done(Option.Some(value)));
            private static Opt<string> Second(string value) => new(Fetch.Done(Option.Some(value)));
            private static Opt<string> Third(string value) => new(Fetch.Done(Option.Some(value)));

            public static Opt<string> Query(string a) =>
                Naxl.Core.Naxl.Do(a, (a) =>
                    {{query}});
        }
        """;

    private static ImmutableList<ClauseDependencyModel> ParseDependencies(string source)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var syntaxTree = CSharpSyntaxTree.ParseText(SourceText.From(source), parseOptions);
        var compilation = CSharpCompilation.Create(
            assemblyName: $"WhereParseTests_{Guid.NewGuid():N}",
            syntaxTrees: [syntaxTree],
            references: GeneratorSemanticTestSupport.GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var semanticModel = compilation.GetSemanticModel(syntaxTree);
        var query = syntaxTree.GetRoot().DescendantNodes().OfType<QueryExpressionSyntax>().Single();
        var clauses = QuerySyntaxClauses.FromQueryExpressionSyntax(query)!;

        return ClauseDependencies.FromQuerySyntaxClauses(clauses, semanticModel) switch
        {
            Success<ImmutableList<ClauseDependencyModel>, ImmutableList<GenerationError>> success => success.Value,
            Failure<ImmutableList<ClauseDependencyModel>, ImmutableList<GenerationError>> failure => throw new InvalidOperationException(string.Join(Environment.NewLine, failure.Error.Select(error => error.Message))),
            _ => throw new InvalidOperationException("Unknown parse result.")
        };
    }

    private static (string[] Errors, string[] GeneratedSources) RunGeneratorAndCompile(string source)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview)
            .WithFeatures(
            [
                new KeyValuePair<string, string>("InterceptorsPreviewNamespaces", "WhereTest.Sample"),
                new KeyValuePair<string, string>("InterceptorsNamespaces", "WhereTest.Sample")
            ]);

        var syntaxTree = CSharpSyntaxTree.ParseText(SourceText.From(source), parseOptions);
        var compilation = CSharpCompilation.Create(
            assemblyName: $"WhereGeneratorTests_{Guid.NewGuid():N}",
            syntaxTrees: [syntaxTree],
            references: GeneratorSemanticTestSupport.GetMetadataReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var generator = new NaxlApplicativeDoGenerator();
        GeneratorDriver driver = CSharpGeneratorDriver.Create([generator.AsSourceGenerator()], parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updatedCompilation, out _);

        var generatedSources = driver.GetRunResult()
            .Results
            .SelectMany(static result => result.GeneratedSources)
            .Select(static sourceResult => sourceResult.SourceText.ToString())
            .ToArray();

        var errors = updatedCompilation.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .Select(static d => d.ToString())
            .ToArray();

        return (errors, generatedSources);
    }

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
}

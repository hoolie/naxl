using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator.Test;

public class ParseTests
{
    [Test]
    public void FromQuerySyntaxClauses_returns_failure_for_unsupported_clause()
    {
        var compilation = CSharpCompilation.Create(
            assemblyName: "ParseTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText("class C {}")],
            references: GeneratorSemanticTestSupport.GetMetadataReferences());
        var semanticModel = compilation.GetSemanticModel(compilation.SyntaxTrees[0]);

        var result = ClauseDependencies.FromQuerySyntaxClauses([new UnsupportedClause()], semanticModel);

        Assert.That(result, Is.TypeOf<Failure<ImmutableList<ClauseDependencyModel>, ImmutableList<GenerationError>>>());

        var failure = (Failure<ImmutableList<ClauseDependencyModel>, ImmutableList<GenerationError>>)result;
        Assert.That(failure.Error, Has.Count.EqualTo(1));
        Assert.That(failure.Error[0].Descriptor, Is.EqualTo(GeneratorDiagnostics.InvalidInvocationData));
        Assert.That(failure.Error[0].Message, Does.Contain("Unsupported query clause"));
    }

    private sealed record UnsupportedClause() : QuerySyntaxClause;
}

using System.Collections.Immutable;

namespace Naxl.Generator.Test;

public class PlanBuildTests
{
    [Test]
    public void Build_returns_specific_failure_for_unsupported_dependency_graph()
    {
        var cyclicDependencies = new ClauseDependencyModel[]
        {
            new FromDependency("pokemon", Microsoft.CodeAnalysis.CSharp.SyntaxFactory.IdentifierName("pokemon"), ["berry"]),
            new FromDependency("berry", Microsoft.CodeAnalysis.CSharp.SyntaxFactory.IdentifierName("berry"), ["pokemon"])
        };
        
        var result = Plan.Build(cyclicDependencies, [], new Empty());

        Assert.That(result, Is.TypeOf<Failure<PlanModel, ImmutableList<GenerationError>>>());

        var failure = (Failure<PlanModel, ImmutableList<GenerationError>>)result;
        Assert.That(failure.Error, Has.Count.EqualTo(1));
        Assert.That(failure.Error[0].Descriptor.Id, Is.EqualTo("NAXL003"));
        Assert.That(failure.Error[0].Message, Is.EqualTo("The query dependencies cannot be planned into an optimized Naxl.Do method."));
    }
}

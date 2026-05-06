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

        Assert.That(result, Is.TypeOf<Failure<PlanModel, GenerationError>>());

        var failure = (Failure<PlanModel, GenerationError>)result;
        Assert.That(failure.Error.Descriptor.Id, Is.EqualTo("NAXL003"));
        Assert.That(failure.Error.Message, Is.EqualTo("The query dependencies cannot be planned into an optimized Naxl.Do method."));
    }
}

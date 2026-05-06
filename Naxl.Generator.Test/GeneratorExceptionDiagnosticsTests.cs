using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Naxl.Generator.Test;

public class GeneratorExceptionDiagnosticsTests
{
    [Test]
    public void Unsupported_dependency_graph_maps_to_specific_diagnostic()
    {
        var location = CSharpSyntaxTree.ParseText("class C {}")
            .GetRoot()
            .GetLocation();

        var diagnostic = GeneratorExceptionDiagnostics.Create(
            new UnsupportedDependencyGraphException("graph not supported"),
            location);

        Assert.That(diagnostic.Id, Is.EqualTo("NAXL003"));
        Assert.That(diagnostic.GetMessage(), Is.EqualTo("graph not supported"));
        Assert.That(diagnostic.Severity, Is.EqualTo(DiagnosticSeverity.Error));
    }

    [Test]
    public void Unexpected_exception_maps_to_generic_generation_failure()
    {
        var location = CSharpSyntaxTree.ParseText("class C {}")
            .GetRoot()
            .GetLocation();

        var diagnostic = GeneratorExceptionDiagnostics.Create(
            new InvalidOperationException("boom"),
            location);

        Assert.That(diagnostic.Id, Is.EqualTo("NAXL002"));
        Assert.That(diagnostic.GetMessage(), Is.EqualTo("boom"));
        Assert.That(diagnostic.Severity, Is.EqualTo(DiagnosticSeverity.Error));
    }
}

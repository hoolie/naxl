using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Naxl.Generator;

[Generator]
public sealed class NaxlApplicativeDoGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var naxlDoInvocations =
            context.SyntaxProvider.CreateSyntaxProvider(
                    static (node, _) => node is InvocationExpressionSyntax,
                    static (ctx, _) => NaxlDoParser.TryParse(ctx))
                .Where(static x => x is not null);

        context.RegisterSourceOutput(naxlDoInvocations, static (spc, invocation) =>
        {
            if (invocation is null)
                return;

            if (!NaxlDoInvocationSignatures.TryCreate(invocation, out var signature, out var diagnostic))
            {
                spc.ReportDiagnostic(diagnostic!);
                return;
            }

            try
            {
                var optimizedDependencies = ClauseDependencies.Optimize(invocation.Dependencies);
                var plan = Plan.Build(optimizedDependencies, [], new Empty());
                var (syntaxTree, _) = Plan.Render(plan);
                var generatedBody = syntaxTree.ToFullString();

                var source = GeneratedMethodRenderer.Render(invocation, signature!, generatedBody);
                var fileName = $"{invocation.ContainingType.Name}.{signature!.MethodName}.g.cs";

                spc.AddSource(fileName, SourceText.From(source, Encoding.UTF8));
            }
            catch (System.Exception ex)
            {
                spc.ReportDiagnostic(Diagnostic.Create(
                    GeneratorDiagnostics.GenerationFailed,
                    invocation.Invocation.GetLocation(),
                    ex.Message));
            }
        });
    }
}

using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Naxl.Generator;

[Generator]
public sealed class NaxlApplicativeDoGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var naxlDoInvocations =
            context.SyntaxProvider.CreateSyntaxProvider(
                    static (node, _) => NaxlDoParser.IsCandidate(node),
                    static (ctx, _) => NaxlDoParser.TryParse(ctx));

        context.RegisterSourceOutput(naxlDoInvocations, static (spc, parseResult) =>
        {
            var generationResult =
                from parsedInvocation in parseResult
                from createdSignature in NaxlDoInvocationSignatures.Create(parsedInvocation)
                from builtPlan in Plan.Build(ClauseDependencies.Optimize(parsedInvocation.Dependencies), [], new Empty())
                from generatedSource in GenerateSource(parsedInvocation, createdSignature, builtPlan)
                select generatedSource;

            generationResult.Switch(
                onSuccess: generatedSource => spc.AddSource(generatedSource.fileName, generatedSource.source),
                onFailure: errors =>
                {
                    foreach (var error in errors)
                        spc.ReportDiagnostic(error.ToDiagnostic(fallbackLocation: error.Location ?? GetFallbackLocation(parseResult)));
                });
        });

        var optimizeMethods =
            context.SyntaxProvider.ForAttributeWithMetadataName(
                NaxlOptimizeMethodParser.AttributeMetadataName,
                static (node, _) => node is Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax,
                static (ctx, _) => NaxlOptimizeMethodParser.TryParse(ctx));

        var optimizeCallSites =
            context.SyntaxProvider.CreateSyntaxProvider(
                    static (node, _) => NaxlOptimizeCallSiteParser.IsCandidate(node),
                    static (ctx, _) => NaxlOptimizeCallSiteParser.TryParse(ctx))
                .Where(static site => site is not null)
                .Collect();

        context.RegisterSourceOutput(
            optimizeMethods.Combine(optimizeCallSites),
            static (spc, pair) => EmitOptimizedMethod(spc, pair.Left, pair.Right));
    }

    private static void EmitOptimizedMethod(
        SourceProductionContext spc,
        Result<NaxlOptimizeMethodModel, ImmutableList<GenerationError>> parseResult,
        ImmutableArray<NaxlOptimizeCallSite?> callSites)
    {
        switch (parseResult)
        {
            case Success<NaxlOptimizeMethodModel, ImmutableList<GenerationError>> success:
            {
                var model = success.Value;
                var locations = callSites
                    .Where(static site => site is not null)
                    .Select(static site => site!)
                    .Where(site => site.Key == model.Key)
                    .GroupBy(static site => site.Location.Data)
                    .Select(static group => group.First().Location)
                    .ToImmutableArray();

                var source = OptimizedMethodRenderer.Render(model, locations);
                var fileName = $"{model.ContainingTypeName}.{model.OptimizedMethodName}.g.cs";
                spc.AddSource(fileName, SourceText.From(source, Encoding.UTF8));
                break;
            }
            case Failure<NaxlOptimizeMethodModel, ImmutableList<GenerationError>> failure:
                foreach (var error in failure.Error)
                    spc.ReportDiagnostic(error.ToDiagnostic());
                break;
        }
    }

    private static Result<(string fileName, SourceText source), ImmutableList<GenerationError>> GenerateSource(
        NaxlDoInvocationModel invocation,
        NaxlDoInvocationSignature signature,
        PlanModel plan)
    {
        try
        {
            var (syntaxTree, _) = Plan.Render(plan);
            var generatedBody = syntaxTree.ToFullString();
            var source = GeneratedMethodRenderer.Render(invocation, signature, generatedBody);
            var fileName = $"{invocation.ContainingType.Name}.{signature.MethodName}.g.cs";

            return Result.Success<(string fileName, SourceText source), ImmutableList<GenerationError>>(
                (fileName, SourceText.From(source, Encoding.UTF8)));
        }
        catch (System.Exception ex)
        {
            return Result.Failure<(string fileName, SourceText source), ImmutableList<GenerationError>>(
                [new GenerationError(GeneratorDiagnostics.GenerationFailed, ex.Message)
                {
                    Location = invocation.Invocation.GetLocation()
                }]);
        }
    }

    private static Location? GetFallbackLocation(
        Result<NaxlDoInvocationModel, ImmutableList<GenerationError>> parseResult) =>
        parseResult is Success<NaxlDoInvocationModel, ImmutableList<GenerationError>> success
            ? success.Value.Invocation.GetLocation()
            : null;
}

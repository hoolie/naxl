using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Naxl.Generator;

static partial class Plan
{
    
    public static Result<PlanModel, GenerationError> Build(
        IReadOnlyList<ClauseDependencyModel> remaining,
        IReadOnlyList<ClauseDependencyModel> available,
        PlanModel existingPlan
    )
    {
        if (remaining.Count == 0)
            return Result.Success<PlanModel, GenerationError>(existingPlan);

        // find all items with exactly one dependency
        // merge them
        // recurse with new input 


        var resolved = available.SelectMany(ClauseDependency.GetBoundNames).ToArray();

        var ready = remaining
            .Where(n => n.DependsOn.All(resolved.Contains))
            .ToList();

        if (ready.Count == 0)
            return Result.Failure<PlanModel, GenerationError>(new GenerationError(
                GeneratorDiagnostics.UnsupportedDependencyGraph,
                "The query dependencies cannot be planned into an optimized Naxl.Do method."));

        // Gruppiere ready-Knoten:
        // - unabhängige Sources/Teilpläne => Zip
        // - Projektionen, die auf neue Werte zugreifen, eher später
        var batch = ChooseMaxParallelBatch(ready);

        switch (batch
            .Select(node => BuildAtomic(node, existingPlan))
            .Collect())
        {
            case Failure<ImmutableList<PlanModel>, ImmutableList<GenerationError>> failure:
                return Result.Failure<PlanModel, GenerationError>(failure.Error.First());

            case Success<ImmutableList<PlanModel>, ImmutableList<GenerationError>> success:
                var batchPlan = ZipAll(success.Value);

                var newAvailable = available.Union(batch).ToList();
                var newRemaining = remaining.Except(batch).ToList();

                return Build(newRemaining, newAvailable, batchPlan);
        }

        throw new ArgumentOutOfRangeException(nameof(batch));
    }

        

        
    private static PlanModel ZipAll(IReadOnlyList<PlanModel> plans)
    {
        if (plans.Count == 0)
            throw new ArgumentException("Mindestens ein Plan ist nötig.");

        if (plans.Count == 1)
            return plans[0];

        if (plans.Count == 2)
            return new ZipPlan(plans[0], plans[1]);

        var mid = plans.Count / 2;

        var left = ZipAll(plans.Take(mid).ToArray());
        var right = ZipAll(plans.Skip(mid).ToArray());

        return new ZipPlan(left, right);
    }


    private static Result<PlanModel, GenerationError> BuildAtomic(ClauseDependencyModel node, PlanModel currentPlan) =>
        node switch
        {
            FromDependency { DependsOn.Count: 0 } from => new Success<PlanModel, GenerationError>(new SourcePlan(from)),
            FromDependency from => new Success<PlanModel, GenerationError>(new BindPlan(currentPlan, from)),
            LetDependency let => new Success<PlanModel, GenerationError>(new MapPlan(currentPlan, let)),
            SelectDependency select => new Success<PlanModel, GenerationError>(new MapPlan(currentPlan, select)),
            MergeDependency merged => Build(
                merged.Children,
                merged.DependsOn.Select(name => new LetDependency(name, IdentifierName(name), Array.Empty<string>())).ToArray(),
                currentPlan),

            _ => throw new ArgumentOutOfRangeException(nameof(node), node, null)
        };


    private static IReadOnlyList<ClauseDependencyModel> ChooseMaxParallelBatch(IReadOnlyList<ClauseDependencyModel> ready)
    {
        var effectful = ready.Where(IsEffectful).ToList();
        return effectful.Count > 0 ? effectful : ready.Take(1).ToList();
    }

    private static bool IsEffectful(ClauseDependencyModel arg) => arg is FromDependency or MergeDependency;

}

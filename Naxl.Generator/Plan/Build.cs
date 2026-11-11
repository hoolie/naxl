using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Naxl.Generator;

internal static partial class Plan
{
    public static Result<PlanModel, ImmutableList<GenerationError>> Build(
        IReadOnlyList<ClauseDependencyModel> remaining,
        IReadOnlyList<ClauseDependencyModel> available,
        PlanModel existingPlan
    )
    {
        if (remaining.Count == 0)
            return PlanResults.Success(existingPlan);

        // find all items with exactly one dependency
        // merge them
        // recurse with new input 


        var resolved = available.SelectMany(ClauseDependency.GetBoundNames).ToArray();

        var ready = remaining
            .Where(n => n.DependsOn.All(resolved.Contains))
            .ToList();

        if (ready.Count == 0)
            return PlanResults.UnsupportedDependencyGraph;

        // Gruppiere ready-Knoten:
        // - unabhängige Sources/Teilpläne => Zip
        // - Projektionen, die auf neue Werte zugreifen, eher später
        var batch = ChooseMaxParallelBatch(ready);

        return batch
            .Select(node => BuildAtomic(node, existingPlan))
            .Collect()
            .MapError(static errors =>
                errors.SelectMany(static nested => nested).ToImmutableList()) // flatten the errors
            .Bind<ImmutableList<PlanModel>, PlanModel, ImmutableList<GenerationError>>(successes =>
            {
                var batchPlan = ZipAll(successes);
                var newAvailable = available.Union(batch).ToList();
                var newRemaining = remaining.Except(batch).ToList();
                return Build(newRemaining, newAvailable, batchPlan);
            });
    }


    private static PlanModel ZipAll(IReadOnlyList<PlanModel> plans)
    {
        var mid = plans.Count / 2;

        return plans.Count switch
        {
            0 => throw new ArgumentException("Mindestens ein Plan ist nötig."),
            1 => plans[0],
            2 => new ZipPlan(plans[0], plans[1]),
            _ => new ZipPlan(
                ZipAll(plans.Take(mid).ToArray()),
                ZipAll(plans.Skip(mid).ToArray()))
        };
    }


    private static Result<PlanModel, ImmutableList<GenerationError>> BuildAtomic(ClauseDependencyModel node,
        PlanModel currentPlan) =>
        node switch
        {
            FromDependency { DependsOn.Count: 0 } from => PlanResults.Success(
                currentPlan is Empty
                    ? new SourcePlan(from)
                    : new BindPlan(currentPlan, from)),
            FromDependency from => PlanResults.Success(new BindPlan(currentPlan, from)),
            LetDependency let => PlanResults.Success(new MapPlan(currentPlan, let)),
            SelectDependency select => PlanResults.Success(new MapPlan(currentPlan, select)),
            MergeDependency merged => Build(
                merged.Children,
                merged.DependsOn.Select(name => new LetDependency(name, IdentifierName(name), Array.Empty<string>()))
                    .ToArray(),
                currentPlan),

            _ => throw new ArgumentOutOfRangeException(nameof(node), node, null)
        };


    private static IReadOnlyList<ClauseDependencyModel> ChooseMaxParallelBatch(
        IReadOnlyList<ClauseDependencyModel> ready)
    {
        var effectful = ready.Where(IsEffectful).ToList();
        return effectful.Count > 0 ? effectful : ready.Take(1).ToList();
    }

    private static bool IsEffectful(ClauseDependencyModel arg) => arg is FromDependency or MergeDependency;

    private static class PlanResults
    {
        public static readonly GenerationError UnsupportedDependencyGraphError = new(
            GeneratorDiagnostics.UnsupportedDependencyGraph,
            "The query dependencies cannot be planned into an optimized Naxl.Do method.");

        public static Result<PlanModel, ImmutableList<GenerationError>> UnsupportedDependencyGraph =>
            Result.Failure<PlanModel, ImmutableList<GenerationError>>([UnsupportedDependencyGraphError]);

        public static Result<PlanModel, ImmutableList<GenerationError>> Success(PlanModel plan) =>
            Result.Success<PlanModel, ImmutableList<GenerationError>>(plan);

        public static Result<PlanModel, ImmutableList<GenerationError>> Propagate(
            IEnumerable<GenerationError> errors) =>
            Result.Failure<PlanModel, ImmutableList<GenerationError>>(errors.ToImmutableList());
    }
}
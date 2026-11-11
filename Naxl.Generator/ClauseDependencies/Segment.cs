using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Naxl.Generator;

internal sealed record QuerySegment(
    IReadOnlyList<ClauseDependencyModel> Clauses,
    WhereDependency? Where);

/// <summary>
///     Splits an ordered query clause list at every <c>where</c>. A <c>where</c> is a hard
///     barrier: the clauses before it form one applicative segment, and the clauses after it are
///     a separate segment that is bound onto the filtered result.
/// </summary>
internal static class QuerySegments
{
    public static IReadOnlyList<QuerySegment> Split(IReadOnlyList<ClauseDependencyModel> dependencies)
    {
        var segments = new List<QuerySegment>();
        var current = new List<ClauseDependencyModel>();

        foreach (var dependency in dependencies)
            if (dependency is WhereDependency where)
            {
                segments.Add(new QuerySegment(current.ToArray(), where));
                current = new List<ClauseDependencyModel>();
            }
            else
            {
                current.Add(dependency);
            }

        segments.Add(new QuerySegment(current.ToArray(), null));
        return segments;
    }
}

internal static class PlanSegments
{
    public static Result<PlanModel, ImmutableList<GenerationError>> Build(IReadOnlyList<QuerySegment> segments)
    {
        PlanModel plan = new Empty();
        var boundNames = new List<string>();

        foreach (var segment in segments)
        {
            var available = boundNames
                .Select(name => (ClauseDependencyModel)new LetDependency(
                    name,
                    IdentifierName(name),
                    Array.Empty<string>()))
                .ToArray();

            var optimized = ClauseDependencies.Optimize(segment.Clauses.ToArray());
            var built = Plan.Build(optimized, available, plan);

            if (built is Failure<PlanModel, ImmutableList<GenerationError>> failure)
                return failure;

            var segmentPlan = ((Success<PlanModel, ImmutableList<GenerationError>>)built).Value;
            plan = segment.Where is null
                ? segmentPlan
                : new WherePlan(segmentPlan, segment.Where);

            boundNames.AddRange(segment.Clauses.SelectMany(ClauseDependency.GetBoundNames));
        }

        return Result.Success<PlanModel, ImmutableList<GenerationError>>(plan);
    }
}

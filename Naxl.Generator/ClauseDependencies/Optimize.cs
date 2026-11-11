using System.Collections.Generic;
using System.Linq;

namespace Naxl.Generator;

internal static partial class ClauseDependencies
{
    public static IReadOnlyList<ClauseDependencyModel> Optimize(ClauseDependencyModel[] dependencies) =>
        FindMergeCandidate(dependencies) switch
        {
            ({ } current, { } next) => Optimize([.. dependencies.Where(x => x != current && x != next), Merge(current, next)]),
            _ => dependencies
        };

    private static (ClauseDependencyModel current, ClauseDependencyModel next) FindMergeCandidate(
        IReadOnlyList<ClauseDependencyModel> dependencies)
    {
        var providersByBoundName = dependencies
            .SelectMany(dependency => ClauseDependency.GetBoundNames(dependency).Select(boundName => (boundName, dependency)))
            .ToDictionary(x => x.boundName, x => x.dependency);

        foreach (var next in dependencies.Where(IsSingleDependencyEffectful))
        {
            // Dependencies may reference names bound before the current segment (e.g. across a
            // `where` barrier); those have no provider here and can never be merged in this segment.
            if (!providersByBoundName.TryGetValue(next.DependsOn[0], out var current))
                continue;

            if (CanMerge(current, next, dependencies))
                return (current, next);
        }

        return default;
    }

    private static bool CanMerge(
        ClauseDependencyModel current,
        ClauseDependencyModel next,
        IReadOnlyList<ClauseDependencyModel> all)
    {
        var currentNames = ClauseDependency.GetBoundNames(current);
        var nextNames = ClauseDependency.GetBoundNames(next);

        return IsEffectful(current)
            && IsEffectful(next)
            && currentNames.Length > 0
            && next.DependsOn.Count == 1
            && currentNames.Contains(next.DependsOn[0])
            && DependentNodes(all, next, currentNames)
                .All(dependencyNode => TransitiveDependencies(all, dependencyNode).Intersect(nextNames).Any());
    }

    private static IEnumerable<ClauseDependencyModel> DependentNodes(
        IReadOnlyList<ClauseDependencyModel> dependencies,
        ClauseDependencyModel next,
        IReadOnlyList<string> currentNames) =>
        dependencies
            .Where(dependency => dependency != next)
            .Where(dependency => ClauseDependency.DependsOnAny(dependency, currentNames));

    private static IEnumerable<string> TransitiveDependencies(
        IReadOnlyList<ClauseDependencyModel> dependencies,
        ClauseDependencyModel dependency) =>
        dependency.DependsOn.Concat(
            dependency.DependsOn.SelectMany(depName =>
                FindProviders(dependencies, depName).SelectMany(provider => TransitiveDependencies(dependencies, provider))));

    private static IReadOnlyList<ClauseDependencyModel> FindProviders(
        IReadOnlyList<ClauseDependencyModel> dependencies,
        string boundName) =>
        dependencies.Where(dependency => ClauseDependency.GetBoundNames(dependency).Contains(boundName)).ToArray();

    private static ClauseDependencyModel Merge(ClauseDependencyModel current, ClauseDependencyModel next) =>
        (current, next) switch
        {
            (MergeDependency a, MergeDependency b) => new MergeDependency(a.Children.Concat(b.Children).ToList(), a.DependsOn),
            (MergeDependency a, var b) => new MergeDependency([.. a.Children, b], a.DependsOn),
            (var a, MergeDependency b) => new MergeDependency([a, .. b.Children], a.DependsOn),
            var (a, b) => new MergeDependency([a, b], a.DependsOn)
        };

    private static bool IsEffectful(ClauseDependencyModel node) =>
        node is FromDependency or MergeDependency;

    private static bool IsSingleDependencyEffectful(ClauseDependencyModel node) =>
        node.DependsOn.Count == 1 && IsEffectful(node);
}

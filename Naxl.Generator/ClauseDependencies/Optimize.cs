using System.Collections.Generic;
using System.Linq;

namespace Naxl.Generator;

internal static partial class ClauseDependencies
{
    public static IReadOnlyList<ClauseDependencyModel> Optimize(ClauseDependencyModel[] dependencies)
    {
        var provider = dependencies
            .SelectMany(d => ClauseDependency.GetBoundNames(d).Select(boundName => (boundName, d)))
            .ToDictionary(tpl => tpl.boundName, tpl => tpl.d);
        return dependencies.Where(node => node.DependsOn.Count == 1 && IsEffectful(node))
                .Select<ClauseDependencyModel, (ClauseDependencyModel, ClauseDependencyModel)>(node =>
                    (provider[node.DependsOn[0]], node)
                )
                .FirstOrDefault(pair => CanMerge(pair.Item1, pair.Item2, dependencies)) switch

            {
                ({ } a, { } b) => Optimize(dependencies.Where(x => x != a && x != b).Append(Merge(a, b))
                    .ToArray()),
                _ => dependencies
            };
    }


    private static bool CanMerge(
        ClauseDependencyModel current,
        ClauseDependencyModel next,
        IReadOnlyList<ClauseDependencyModel> all)
    {
        if (!IsEffectful(current) || !IsEffectful(next))
            return false;

        var currentNames = ClauseDependency.GetBoundNames(current);
        if (currentNames.Length == 0)
            return false;

        if (next.DependsOn.Count != 1)
            return false;

        if (!next.DependsOn.All(currentNames.Contains))
            return false;
        return all.Where(x => x != next).Where(x => ClauseDependency.DependsOnAny(x, currentNames)).All(dep =>
            TransitiveDependencies(all, dep).Intersect(ClauseDependency.GetBoundNames(next)).Any());
    }


    private static IEnumerable<string> TransitiveDependencies(IReadOnlyList<ClauseDependencyModel> deps,
        ClauseDependencyModel dep) =>
        dep.DependsOn.Concat(dep.DependsOn.SelectMany(depName =>
            FindProviders(deps, depName).SelectMany(x => TransitiveDependencies(deps, x))));

    private static IReadOnlyList<ClauseDependencyModel> FindProviders(IReadOnlyList<ClauseDependencyModel> deps,
        string boundName) =>
        deps.Where(x => ClauseDependency.GetBoundNames(x).Contains(boundName)).ToArray();

    private static ClauseDependencyModel Merge(ClauseDependencyModel clauseDependency,
        ClauseDependencyModel clauseDependencies1)
    {
        return (clauseDependencies: clauseDependency, clauseDependencies1) switch
        {
            (MergeDependency a, MergeDependency b) => new MergeDependency(a.Children.Concat(b.Children).ToList(),
                a.DependsOn),
            (MergeDependency a, var b) => new MergeDependency([..a.Children, b], a.DependsOn),
            (var a, MergeDependency b) => new MergeDependency([a, ..b.Children], a.DependsOn),
            var (a, b) => new MergeDependency([a, b], a.DependsOn)
        };
    }

    private static bool IsEffectful(ClauseDependencyModel node) =>
        node is FromDependency or MergeDependency;
}

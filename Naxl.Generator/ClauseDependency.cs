using System;
using System.Collections.Generic;
using System.Linq;

namespace Naxl.Generator;

internal class ClauseDependency
{
    public static string[] GetBoundNames(ClauseDependencyModel clause) =>
        clause switch
        {
            FromDependency f => [f.BoundName],
            LetDependency l => [l.BoundName],
            MergeDependency m => m.Children.SelectMany(GetBoundNames).ToArray(),
            SelectDependency => [],
            WhereDependency => [],
            _ => throw new ArgumentOutOfRangeException(nameof(clause))
        };

            

        
    public static bool DependsOnAny(ClauseDependencyModel dep, IReadOnlyList<string> boundNames) =>
        dep.DependsOn.Any(boundNames.Contains);
}
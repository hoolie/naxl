#pragma warning disable NUnit1027

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using FsCheck;
using FsCheck.NUnit;
using Naxl.Generator;
using PropertyAttribute = FsCheck.NUnit.PropertyAttribute;
using Random = System.Random;

namespace Naxl.Generator.Test;

public class GeneratorPropertyTests
{
    [FsCheck.NUnit.Property]
    public Property FromClause_Depends_On_Previous_Only(NonNegativeInt seed)
    {
        var random = new Random(seed.Item);
        var deps = GenerateValidDependencies(random, 5);

        var fromDeps = deps.OfType<FromDependency>().ToList();
        
        // Log all from clauses and their dependencies
        var allFromInfo = string.Join("; ", fromDeps.Select(f => $"{f.BoundName}([{string.Join(",", f.DependsOn)}])"));
        Console.WriteLine($"[DEBUG] seed={seed.Item}: fromDeps={fromDeps.Count}, info=[{allFromInfo}]");

        if (fromDeps.Count <= 1)
            return true.ToProperty().Collect($"fromDeps: {fromDeps.Count}, [{allFromInfo}]");

        var boundNames = new HashSet<string> { "ctx" };
        var result = true;
        var errorMsg = "";

        foreach (var from in fromDeps)
        {
            var allDepsArePrevious = from.DependsOn.All(boundNames.Contains);
            if (!allDepsArePrevious)
            {
                var missing = from.DependsOn.Where(d => !boundNames.Contains(d)).ToList();
                errorMsg = $"From '{from.BoundName}' depends on [{string.Join(",", from.DependsOn)}] but only [{string.Join(",", boundNames)}] are resolved";
                Console.WriteLine($"[DEBUG] FAIL: {errorMsg}");
            }
            result = result && allDepsArePrevious;
            boundNames.Add(from.BoundName);
        }

        return result.ToProperty().Collect(result ? $"OK: [{allFromInfo}]" : $"FAIL: {errorMsg}");
    }

    [FsCheck.NUnit.Property]
    public Property Optimization_Preserves_All_Clauses(NonNegativeInt seed)
    {
        var random = new Random(seed.Item);
        var deps = GenerateValidDependencies(random, 5);
        var originalCount = deps.Count;
        var optimized = ClauseDependencies.Optimize(deps.ToArray());

        var allBoundNames = GetAllBoundNames(deps);
        var optimizedBoundNames = GetAllBoundNames(optimized);

        var result = allBoundNames.SetEquals(optimizedBoundNames);
        return result.ToProperty().Collect($"original: {originalCount}, optimized: {optimized.Count}");
    }

    [FsCheck.NUnit.Property]
    public Property Dependency_Graph_Has_No_Cycles(NonNegativeInt seed)
    {
        var random = new Random(seed.Item);
        var deps = GenerateValidDependencies(random, 5);
        Console.WriteLine($"[DEBUG] seed={seed.Item}, deps.Count={deps.Count}");

        try
        {
            var resolved = new HashSet<string>();

            foreach (var dep in deps)
            {
                if (dep.DependsOn.Count == 0)
                {
                    if (dep is FromDependency fromDep)
                        resolved.Add(fromDep.BoundName);
                    continue;
                }

                var canResolve = dep.DependsOn.All(d => resolved.Contains(d));
                if (!canResolve)
                {
                    var missing = dep.DependsOn.Where(d => !resolved.Contains(d)).ToList();
                    var msg = $"Cannot resolve deps: [{string.Join(",", missing)}], resolved: [{string.Join(",", resolved)}]";
                    Console.WriteLine($"[DEBUG] FAIL: {msg}");
                    return false.ToProperty().Collect(msg);
                }

                if (dep is FromDependency fromDep2)
                    resolved.Add(fromDep2.BoundName);
                else if (dep is LetDependency let)
                    resolved.Add(let.BoundName);
            }
            return true.ToProperty().Collect($"resolved: [{string.Join(",", resolved)}]");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DEBUG] Exception: {ex.Message}");
            return false.ToProperty().Collect($"Exception: {ex.Message}");
        }
    }

    [FsCheck.NUnit.Property]
    public Property Plan_Builds_For_Valid_Dependencies(NonNegativeInt seed)
    {
        var random = new Random(seed.Item);
        var count = 4 + (seed.Item % 5);
        var deps = GenerateValidDependencies(random, count);

        try
        {
            var optimized = ClauseDependencies.Optimize(deps.ToArray());
            var plan = Plan.Build(optimized, [], new Empty());
            return (plan != null).ToProperty().Collect($"deps: {deps.Count}, optimized: {optimized.Count}");
        }
        catch (Exception ex)
        {
            return false.ToProperty().Collect($"Exception: {ex.GetType().Name} - {ex.Message}");
        }
    }

    [FsCheck.NUnit.Property]
    public Property Merge_Dependency_Creates_Valid_Plan(NonNegativeInt seed)
    {
        var random = new Random(seed.Item);
        var deps = GenerateValidDependencies(random, 3);

        var toMerge = deps.Take(2).ToList();
        if (toMerge.Count < 2)
            return true.ToProperty();

        var merged = new MergeDependency(toMerge, toMerge[0].DependsOn);
        var remaining = deps.Skip(2).Append(merged).ToList();

        try
        {
            var plan = Plan.Build(remaining, [], new Empty());
            return (plan != null).ToProperty();
        }
        catch
        {
            return false.ToProperty();
        }
    }

    [FsCheck.NUnit.Property]
    public Property Plan_Contains_All_Sources(NonNegativeInt seed)
    {
        var random = new Random(seed.Item);
        var deps = GenerateValidDependencies(random, 4);
        Console.WriteLine($"[DEBUG] seed={seed.Item}, deps.Count={deps.Count}");

        var sources = deps.OfType<FromDependency>().ToList();
        Console.WriteLine($"[DEBUG] sources.Count={sources.Count}");

        if (sources.Count == 0)
            return true.ToProperty().Collect("No sources generated");

        try
        {
            var plan = Plan.Build(deps, [], new Empty());
            var sourceCount = CountSources(plan);
            var result = sourceCount == sources.Count;
            var msg = result 
                ? $"OK: {sourceCount} sources in plan, {sources.Count} expected"
                : $"FAIL: {sourceCount} sources in plan, {sources.Count} expected";
            Console.WriteLine($"[DEBUG] {msg}");
            return result.ToProperty().Collect(msg);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DEBUG] Exception: {ex.GetType().Name} - {ex.Message}");
            return false.ToProperty().Collect($"Exception: {ex.GetType().Name} - {ex.Message}");
        }
    }

    // [FsCheck.NUnit.Property]
    // public Property FromClause_Depends_On_Previous_Only(NonNegativeInt seed)
    // {
    //     var random = new Random(seed.Item);
    //     var deps = GenerateValidDependencies(random, 5);
    //     Console.WriteLine($"[DEBUG] seed={seed.Item}, deps.Count={deps.Count}");
    //     foreach(var dep in deps )
    //         Console.WriteLine(dep);
    //
    //     var fromDeps = deps.OfType<FromDependency>().ToList();
    //     Console.WriteLine($"[DEBUG] fromDeps.Count={fromDeps.Count}");
    //
    //     if (fromDeps.Count <= 1)
    //         return true.ToProperty().Collect($"fromDeps: {fromDeps.Count}");
    //
    //     var boundNames = new HashSet<string> { "ctx" };
    //     var result = true;
    //     var errorMsg = "";
    //
    //     foreach (var from in fromDeps)
    //     {
    //         var allDepsArePrevious = from.DependsOn.All(boundNames.Contains);
    //         if (!allDepsArePrevious)
    //         {
    //             var missing = from.DependsOn.Where(d => !boundNames.Contains(d)).ToList();
    //             errorMsg = $"From '{from.BoundName}' depends on [{string.Join(",", from.DependsOn)}] but only [{string.Join(",", boundNames)}] are resolved. Missing: [{string.Join(",", missing)}]";
    //             Console.WriteLine($"[DEBUG] FAIL: {errorMsg}");
    //         }
    //         result = result && allDepsArePrevious;
    //         boundNames.Add(from.BoundName);
    //     }
    //
    //     return result.ToProperty().Collect(result ? "OK" : errorMsg);
    // }

    [FsCheck.NUnit.Property]
    public Property Render_Produces_Valid_Syntax(NonNegativeInt seed)
    {
        var random = new Random(seed.Item);
        var deps = GenerateValidDependencies(random, 3);

        try
        {
            var optimized = ClauseDependencies.Optimize(deps.ToArray());
            var plan = Plan.Build(optimized, [], new Empty());
            var (syntax, scope) = Plan.Render(plan);

            var valid = syntax != null && scope.Count > 0;
            return valid.ToProperty();
        }
        catch
        {
            return false.ToProperty();
        }
    }

    private static List<ClauseDependencyModel> GenerateValidDependencies(Random random, int count)
    {
        var deps = new List<ClauseDependencyModel>();
        var boundNames = new List<string>();

        var firstSource = new FromDependency(
            "ctx",
            ParseExpression("Fetch.Request(new GetPokemon(\"pikachu\"))"),
            Array.Empty<string>());
        deps.Add(firstSource);
        boundNames.Add("ctx");

        for (int i = 0; i < count - 1; i++)
        {
            var depType = random.Next(4);
            var depIndex = random.Next(boundNames.Count);

            switch (depType)
            {
                case 0:
                case 1:
                    var fromName = $"v{i + 1}";
                    deps.Add(new FromDependency(
                        fromName,
                        ParseExpression($"Fetch.Request(new GetPokemon(\"{fromName}\"))"),
                        new[] { boundNames[depIndex] }));
                    boundNames.Add(fromName);
                    break;
                case 2:
                    var letName = $"let{i + 1}";
                    deps.Add(new LetDependency(
                        letName,
                        ParseExpression($"{boundNames[depIndex]}.Weight"),
                        new[] { boundNames[depIndex] }));
                    boundNames.Add(letName);
                    break;
                case 3:
                    deps.Add(new SelectDependency(
                        ParseExpression($"{boundNames[depIndex]}.ToString()"),
                        new[] { boundNames[depIndex] }));
                    break;
            }
        }

        return deps;
    }

    private static HashSet<string> GetAllBoundNames(IReadOnlyList<ClauseDependencyModel> deps)
    {
        var names = new HashSet<string>();
        foreach (var dep in deps)
        {
            foreach (var name in ClauseDependency.GetBoundNames(dep))
            {
                names.Add(name);
            }
        }
        return names;
    }

    private static int CountSources(PlanModel plan)
    {
        return plan switch
        {
            SourcePlan => 1,
            MapPlan mp => CountSources(mp.Input),
            BindPlan bp => CountSources(bp.Input),
            ZipPlan zp => CountSources(zp.Left) + CountSources(zp.Right),
            Empty => 0,
            _ => 0
        };
    }

    private static ExpressionSyntax ParseExpression(string expr)
    {
        return CSharpSyntaxTree.ParseText($"{expr}").GetRoot().DescendantNodes()
            .OfType<ExpressionSyntax>()
            .First();
    }
}

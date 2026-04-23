using System;
using FsCheck;

#pragma warning disable NUnit1027

namespace Naxl.Core.Test;

public class FetchPropertyTests
{
    private static IRuntime EmptyRuntime => new InMemoryRuntime();

    [FsCheck.NUnit.Property]
    public Property Map_Is_Identity(int value)
    {
        var fetch = Fetch.Done(value);
        var mapped = fetch.Map(x => x);

        var originalStep = fetch(EmptyRuntime);
        var mappedStep = mapped(EmptyRuntime);

        var result = originalStep.ToString() == mappedStep.ToString();
        return result.ToProperty().Classify(value > 100, "value > 100").Classify(value <= 100, "value <= 100");
    }

    [FsCheck.NUnit.Property]
    public Property Map_Is_Compositional(int value)
    {
        var fetch = Fetch.Done(value);
        Func<int, int> f = x => x + 1;
        Func<int, int> g = x => x * 2;

        var composed = fetch.Map(f).Map(g);
        var direct = fetch.Map(x => g(f(x)));

        var composedStep = composed(EmptyRuntime);
        var directStep = direct(EmptyRuntime);

        var result = composedStep.ToString() == directStep.ToString();
        return result.ToProperty().Classify(value > 50, "value > 50").Classify(value <= 50, "value <= 50");
    }

    [FsCheck.NUnit.Property]
    public Property Bind_Satisfies_Left_Identity(int value)
    {
        Fetch<string> f(int i) => Fetch.Done(i.ToString());

        var fetch = Fetch.Done(value);
        var bound = fetch.Bind(f);

        var boundStep = bound(EmptyRuntime);
        var fStep = f(value)(EmptyRuntime);

        var result = boundStep.ToString() == fStep.ToString();
        return result.ToProperty().Collect($"value: {value}");
    }

    [FsCheck.NUnit.Property]
    public Property Bind_Satisfies_Right_Identity(int value)
    {
        var fetch = Fetch.Done(value);
        var bound = fetch.Bind(Fetch.Done);

        var boundStep = bound(EmptyRuntime);
        var fetchStep = fetch(EmptyRuntime);

        var result = boundStep.ToString() == fetchStep.ToString();
        return result.ToProperty().Collect($"value: {value}");
    }

    [FsCheck.NUnit.Property]
    public Property Bind_Is_Associative(int value)
    {
        Fetch<int> f(int i) => Fetch.Done(i + 1);
        Fetch<int> g(int i) => Fetch.Done(i * 2);

        var fetch = Fetch.Done(value);

        var left = fetch.Bind(f).Bind(g);
        var right = fetch.Bind(x => f(x).Bind(g));

        var leftStep = left(EmptyRuntime);
        var rightStep = right(EmptyRuntime);

        var result = leftStep.ToString() == rightStep.ToString();
        return result.ToProperty().Classify(value > 10, "value > 10").Classify(value <= 10, "value <= 10");
    }

    [FsCheck.NUnit.Property]
    public Property Select_Is_Alias_For_Map(int value)
    {
        var fetch = Fetch.Done(value);
        var mapped = fetch.Select(x => x.ToString());
        var step = mapped(EmptyRuntime);

        var result = ((Done<string>)step).Value == value.ToString();
        return result.ToProperty();
    }

    [FsCheck.NUnit.Property]
    public Property Zip_Is_Functorial(int a, int b)
    {
        var fetchA = Fetch.Done(a);
        var fetchB = Fetch.Done(b);
        var zipped = fetchA.Zip(fetchB, (x, y) => x + y);

        var step = zipped(EmptyRuntime);

        var result = ((Done<int>)step).Value == a + b;
        return result.ToProperty();
    }

    [FsCheck.NUnit.Property(MaxTest = 100)]
    public Property Traverse_Collects_Results(NonNegativeInt length)
    {
        var items = Enumerable.Range(0, length.Item).ToArray();
        var fetch = items.Traverse(x => Fetch.Done(x * 2));

        var step = fetch(EmptyRuntime);
        var results = ((Done<IReadOnlyList<int>>)step).Value;

        var expected = items.Select(x => x * 2).ToArray();
        var result = results.SequenceEqual(expected);
        return result.ToProperty().Collect($"length: {length}");
    }
}
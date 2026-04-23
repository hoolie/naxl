using Naxl.Core;

namespace Naxl.Core.Test;

public class FetchTests
{
    private static IRuntime EmptyRuntime => new InMemoryRuntime();

    [NUnit.Framework.Test]
    public void Done_returns_value()
    {
        var fetch = Fetch.Done(42);
        var step = fetch(EmptyRuntime);
        Assert.That(step, Is.TypeOf<Done<int>>());
        Assert.That(((Done<int>)step).Value, Is.EqualTo(42));
    }

    [NUnit.Framework.Test]
    public void Map_is_identity()
    {
        var fetch = Fetch.Done(1);
        var mapped = fetch.Map(x => x);
        var step = mapped(EmptyRuntime);
        Assert.That(((Done<int>)step).Value, Is.EqualTo(1));
    }

    [NUnit.Framework.Test]
    public void Map_is_compositional()
    {
        var fetch = Fetch.Done(1);
        var f = (int x) => x + 1;
        var g = (int x) => x * 2;

        var composed = fetch.Map(f).Map(g);
        var direct = fetch.Map(x => g(f(x)));

        var composedStep = composed(EmptyRuntime);
        var directStep = direct(EmptyRuntime);

        Assert.That(composedStep, Is.EqualTo(directStep));
    }

    [NUnit.Framework.Test]
    public void Bind_satisfies_left_identity()
    {
        Fetch<string> f(int i) => Fetch.Done(i.ToString());
        var fetch = Fetch.Done(1);
        var bound = fetch.Bind(f);

        var step = bound(EmptyRuntime);
        Assert.That(((Done<string>)step).Value, Is.EqualTo("1"));
    }

    [NUnit.Framework.Test]
    public void Bind_satisfies_right_identity()
    {
        var fetch = Fetch.Done(1);
        var bound = fetch.Bind(Fetch.Done);

        var step = bound(EmptyRuntime);
        Assert.That(((Done<int>)step).Value, Is.EqualTo(1));
    }

    [NUnit.Framework.Test]
    public void Bind_is_associative()
    {
        var fetch = Fetch.Done(1);
        Fetch<int> f(int i) => Fetch.Done(i + 1);
        Fetch<int> g(int i) => Fetch.Done(i * 2);

        var left = fetch.Bind(f).Bind(g);
        var right = fetch.Bind(x => f(x).Bind(g));

        var leftStep = left(EmptyRuntime);
        var rightStep = right(EmptyRuntime);

        Assert.That(leftStep, Is.EqualTo(rightStep));
    }

    [NUnit.Framework.Test]
    public void Zip_is_functorial()
    {
        var a = Fetch.Done(1);
        var b = Fetch.Done(2);
        var zipped = a.Zip(b, (x, y) => x + y);

        var step = zipped(EmptyRuntime);
        Assert.That(((Done<int>)step).Value, Is.EqualTo(3));
    }

    [NUnit.Framework.Test]
    public void Traverse_collects_results()
    {
        var items = new[] { 1, 2, 3 };
        var fetch = items.Traverse(x => Fetch.Done(x * 2));

        var step = fetch(EmptyRuntime);
        var results = ((Done<IReadOnlyList<int>>)step).Value;
        Assert.That(results, Is.EqualTo(new[] { 2, 4, 6 }));
    }

    [NUnit.Framework.Test]
    public void Select_is_alias_for_Map()
    {
        var fetch = Fetch.Done(1);
        var mapped = fetch.Select(x => x.ToString());
        var step = mapped(EmptyRuntime);

        Assert.That(((Done<string>)step).Value, Is.EqualTo("1"));
    }
}

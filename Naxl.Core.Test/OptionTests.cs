using Naxl.Core;

namespace Naxl.Core.Test;

public class OptionTests
{
    [NUnit.Framework.Test]
    public void Map_identity_on_Some()
    {
        var opt = new Some<int>(5);
        var result = opt.Map(x => x);
        Assert.That(result, Is.EqualTo(opt));
    }

    [NUnit.Framework.Test]
    public void Map_identity_on_None()
    {
        var opt = new None<int>();
        var result = opt.Map(x => x);
        Assert.That(result, Is.EqualTo(opt));
    }

    [NUnit.Framework.Test]
    public void Map_composes_correctly()
    {
        var opt = new Some<int>(2);
        var f = (int x) => x + 1;
        var g = (int x) => x * 3;

        var composed = opt.Map(f).Map(g);
        var direct = opt.Map(x => g(f(x)));

        Assert.That(composed, Is.EqualTo(direct));
    }

    [NUnit.Framework.Test]
    public void Map_preserves_none()
    {
        var none = new None<int>();
        var mapped = none.Map(x => x + 1);
        Assert.That(mapped, Is.TypeOf<None<int>>());
    }

    [NUnit.Framework.Test]
    public void Map_transforms_value()
    {
        var some = new Some<int>(5);
        var mapped = some.Map(x => x * 2);
        Assert.That(((Some<int>)mapped).Value, Is.EqualTo(10));
    }

    [NUnit.Framework.Test]
    public void Match_returns_value_for_Some()
    {
        var some = new Some<string>("hello");
        var result = some.Match(() => "fallback");
        Assert.That(result, Is.EqualTo("hello"));
    }

    [NUnit.Framework.Test]
    public void Match_returns_fallback_for_None()
    {
        var none = new None<string>();
        var result = none.Match(() => "fallback");
        Assert.That(result, Is.EqualTo("fallback"));
    }
}

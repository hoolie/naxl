using System;
using Naxl.Core;
using Naxl.Core.Utils;
using NUnit.Framework;

namespace Naxl.Core.Test;

[TestFixture]
public class OptionRandomizedTests
{
    private readonly Random _random = new(12345);

    private int NextF() => _random.Next(1, 10);
    private int NextG() => _random.Next(2, 5);

    private Option<int> RandomOption()
    {
        return _random.Next(2) == 0 
            ? new None<int>() 
            : new Some<int>(_random.Next(100));
    }

    [Test]
    public void Map_is_identity([Range(0, 99)] int iteration)
    {
        var opt = RandomOption();
        var result = opt.Map(x => x);
        Assert.That(result, Is.EqualTo(opt), $"Failed at iteration {iteration}");
    }

    [Test]
    public void Map_is_compositional([Range(0, 99)] int iteration)
    {
        var opt = RandomOption();
        
        // Use fixed values to avoid lambda capture issues
        var fVal = NextF();
        var gVal = NextG();
        var f = (int x) => x + fVal;
        var g = (int x) => x * gVal;

        var composed = opt.Map(f).Map(g);
        var direct = opt.Map(x => g(f(x)));

        Assert.That(composed, Is.EqualTo(direct), 
            $"iteration={iteration}, opt={opt}, fVal={fVal}, gVal={gVal}");
    }

    [Test]
    public void Map_preserves_None([Range(0, 199)] int iteration)
    {
        var opt = RandomOption();
        if (opt is None<int>)
        {
            var mapped = opt.Map(x => x + 1);
            Assert.That(mapped, Is.TypeOf<None<int>>());
        }
    }

    [Test]
    public void Map_transforms_value([Range(0, 199)] int iteration)
    {
        var opt = RandomOption();
        if (opt is Some<int> some)
        {
            var mapped = opt.Map(x => x + 1);
            Assert.That(((Some<int>)mapped).Value, Is.EqualTo(some.Value + 1));
        }
    }

    [Test]
    public void Match_returns_fallback_for_None([Range(0, 99)] int iteration)
    {
        var none = new None<string>();
        var fallback = $"fallback-{iteration}";
        var result = none.Match(() => fallback);
        Assert.That(result, Is.EqualTo(fallback));
    }

    [Test]
    public void Match_returns_value_for_Some([Range(0, 99)] int iteration)
    {
        var value = $"value-{iteration}-{_random.Next()}";
        var some = new Some<string>(value);
        var result = some.Match(() => "fallback");
        Assert.That(result, Is.EqualTo(value));
    }
}

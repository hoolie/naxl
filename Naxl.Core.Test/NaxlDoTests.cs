using System.Threading.Tasks;

namespace Naxl.Core.Test;

public class NaxlDoTests
{
    [Test]
    public async Task Do_supports_ten_captured_arguments()
    {
        var fetch = Naxl.Do(
            "a",
            "b",
            "c",
            "d",
            "e",
            "f",
            "g",
            "h",
            "i",
            "j",
            (a, b, c, d, e, f, g, h, i, j) => Fetch.Done(string.Concat(a, b, c, d, e, f, g, h, i, j)));

        var result = await Runner.Execute<string, object>(fetch, _ => Task.FromResult(new object()));

        Assert.That(result, Is.EqualTo("abcdefghij"));
    }
}

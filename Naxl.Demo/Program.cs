using System.Diagnostics;
using Naxl.Core;
using Naxl.Demo.Models;
using Naxl.Demo.Requests;

namespace Naxl.Demo;

internal class Program
{
    public static async Task Main(string[] args)
    {
        var sw = Stopwatch.StartNew();
        var result = await Runner.Execute(Programs.Demo.GetReport("pikachu"), new RequestHandler());
        sw.Stop();
        Console.WriteLine(PokemonReport.Format(result));

        Console.WriteLine($"Fetched in {sw.ElapsedMilliseconds} ms");
    }
}

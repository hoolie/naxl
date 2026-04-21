using System.Diagnostics;
using Naxl.Core;
using Naxl.Demo;

namespace Naxl.Generated;
internal class Program
{
    public static Fetch<Demo.PokemonDto>  pokemon(string name) =>
        Fetch.Request(new Demo.GetPokemon(name));

    public static Fetch<BerryDto> berry(string name) =>
        Fetch.Request(new GetBerry(name));


    [Optimize]
    public static Fetch<string> MyProgram(string pokeA) =>
        from a in Fetch.Request(new Demo.GetPokemon(pokeA))
        from b in Fetch.Request(new Demo.GetSpecies(a.Name))
        from c in Fetch.Request(new GetEvolutionChain(b))
        from cheri in Fetch.Request(new GetBerry("cheri"))
        select $"pokemons {a.Name} evolves from {c.Chain.EvolvesTo.First()}; berry {cheri.Name} has size {cheri.Size}";
    public static async Task Main(string[] args)
    {
         var x = default(Tuple<string, string>);
       

        var pokeA = "pikachu";
        var pokeB = "snorlax";

        // var program = Naxl.Core.Naxl.Do(() => 
        //     from a in pokemon(pokeA)
        //     from b in pokemon(pokeB)
        //     let totalWeight = a.Weight + b.Weight
        //     from cheri in berry("cheri")
        //     select $"pokemons weighs {totalWeight}; berry {cheri.Name} has size {cheri.Size}"
        // );
        // var program =
        //         pokemon(pokeA).Zip(pokemon(pokeB), (a, b) => a.Weight + b.Weight).Zip(berry("cheri"),
        //             (totalWeight, cheri) => $"pokemons weighs {totalWeight}; berry {cheri.Name} has size {cheri.Size}")
        //     ;
        // var program2 = Naxl.Core.Naxl.Do(() => 
        //     from a in pokemon(pokeA)
        //     from b in a.Species
        //     from cheri in berry("cheri")
        //     select $"pokemons {a.Name} evolves from {b.EvolvesFrom}; berry {cheri.Name} has size {cheri.Size}"
        // );


        // var program2 =
        //     pokemon(pokeA)
        //         .Bind(a => a.Species
        //             .Zip(berry("cheri"),
        //                 (b, cheri) =>
        //                     $"pokemons {a.Name} evolves from {b.EvolvesFrom}; berry {cheri.Name} has size {cheri.Size}"));
        ;
        // var program2 =
        //     berry("cheri").Zip(pokemon(pokeA).Bind (a => a.Species.Map(b => (a,b))), (cheri,tpl) => 
        //        $"pokemons {tpl.a.Name} evolves from {tpl.b.EvolvesFrom}; berry {cheri.Name} has size {cheri.Size}");
        // ;

        // var run = 
        //
        //         berry("cheri")
        //             .Zip(pokemon("pikachu")
        //                 .Bind(a=>a.Species
        //                     .Map(b=>new{a,b})),(cheri,right)=>new{cheri,right.a,right.b}).Map(ctx=>$"pokemons {ctx.a.Name} evolves from {ctx.b.EvolvesFrom}; berry {ctx.cheri.Name} has size {ctx.cheri.Size}"
        //             )
        //         ;

        // pokemon("pikachu").Zip(
        //     berry("cheri"),
        //     (p, b) => $"{p.Name} weighs {p.Weight}; berry {b.Name} has size {b.Size}");
        var sw = Stopwatch.StartNew();
        var result = await Runner.Execute(Demo.Demo.GetReport(pokeA), new RequestHandler());
        sw.Stop();
        Console.WriteLine(PokemonReport.Format(result));

        Console.WriteLine($"Fetched in {sw.ElapsedMilliseconds} ms");
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Naxl.Core;
using Naxl.Demo;

public abstract record DomainReq;


public sealed record GetPokemon(string Name) : IRequest<PokemonDto>;
public sealed record GetBerry(string Name) : IRequest<BerryDto>;

public abstract record DomainRes;

public sealed record SpeciesDto(
    string EvolvesFrom) : DomainRes;
public sealed record PokemonDto(
    string Name,
    int Height,
    Fetch<SpeciesDto> Species,
    int Weight) : DomainRes;

public sealed record BerryDto(
    string Name,
    int Size,
    int Smoothness) : DomainRes;
    

public delegate T[] RequestBatchHandler<T>(IRequest<T>[] req);
public class RequestHandler : IRequestBatchHandler
{
    public Task ExecuteBatchAsync(IReadOnlyList<IRequest> requests, IRuntime runtime,
        CancellationToken cancellationToken = default) =>
        Task.WhenAll(requests.Select(req => req switch
        {
            GetPokemon getPokemon => PokeApi.FetchPokemon(getPokemon.Name).Then(object (x) => x ),
            GetBerry getBerry => PokeApi.FetchBerry(getBerry.Name).Then(object (x) => x ),
            GetSpecies species => PokeApi.FetchSpecies(species.Url).Then(object (x) => x ),
            GetAbility getAbility => PokeApiDemo.FetchAbility(getAbility.Name).Then(object (x) => x ),
            Naxl.Demo.GetSpecies getSpecies => PokeApiDemo.FetchSpecies(getSpecies.Name).Then(object (x) => x ),
            Naxl.Demo.GetPokemon getPokemon => PokeApiDemo.FetchPokemon(getPokemon.Name).Then(object (x) => x ),
            GetEvolutionChain getEvolutionChain => PokeApiDemo.FetchEvolutionChain(getEvolutionChain.dto).Then(object (x) => x ),
            GetTypeInfo getTypeInfo => PokeApiDemo.FetchTypeInfo(getTypeInfo.Name).Then(object (x) => x ),
            
            _ => throw new ArgumentOutOfRangeException(nameof(req))
        })).Then(res =>
        {
            foreach (var (req, resp) in requests.Zip(res))
            {
                runtime.Add(req,resp);
            }
        });
}

internal sealed record GetSpecies(string Url) : IRequest<SpeciesDto>;
public static class PokeApi
{

        
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("https://pokeapi.co/api/v2/")
    };

    public static async Task<object> InternalFetch(
        IReadOnlyList<IRequest> requests)
    {
        var tasks = requests.Select(FetchOne).ToArray();
        return await Task.WhenAll(tasks);
    }

    public  static async Task<DomainRes> FetchOne(IRequest req) =>
        req switch
        {
            GetPokemon(var name) => await FetchPokemon(name),
            GetBerry(var name)   => await FetchBerry(name),
            _ => throw new ArgumentOutOfRangeException(nameof(req))
        };

    public static async Task<PokemonDto> FetchPokemon(string name)
    {
        using var response = await Http.GetAsync($"pokemon/{name}/");
        Console.WriteLine($"{DateTime.Now}: Requesting Pokemon {name}");
        await Task.Delay(1000);
        Console.WriteLine($"{DateTime.Now}: Fetched Pokemon {name}");
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        return new PokemonDto(
            root.GetProperty("name").GetString()!,
            root.GetProperty("height").GetInt32(),
            Fetch.Request(new GetSpecies(root.GetProperty("species").GetProperty("url").GetString()!)),
            root.GetProperty("weight").GetInt32());
    }

    public static async Task<BerryDto> FetchBerry(string name)
    {
        using var response = await Http.GetAsync($"berry/{name}/");
        response.EnsureSuccessStatusCode();
        Console.WriteLine($"{DateTime.Now}: Requesting berry {name}");
        await Task.Delay(2000);
        Console.WriteLine($"{DateTime.Now}: Fetched berry {name}");

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        return new BerryDto(
            root.GetProperty("name").GetString()!,
            root.GetProperty("size").GetInt32(),
            root.GetProperty("smoothness").GetInt32());
    }

    public static async Task<SpeciesDto> FetchSpecies(string speciesUrl)
    {

                
        using var response = await Http.GetAsync(speciesUrl);
        response.EnsureSuccessStatusCode();
        Console.WriteLine($"{DateTime.Now}: Requesting species {speciesUrl}");
        await Task.Delay(1000);
        Console.WriteLine($"{DateTime.Now}: Fetched species {speciesUrl}");

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        return new SpeciesDto(
            root.GetProperty("evolves_from_species").GetProperty("name").GetString()!);
    }
}

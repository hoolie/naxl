using System.Text.Json;

namespace naxl.core;

public abstract record DomainReq;

public sealed record GetPokemon(string Name) : DomainReq;
public sealed record GetBerry(string Name) : DomainReq;

public abstract record DomainRes;

public sealed record PokemonDto(
    string Name,
    int Height,
    int Weight) : DomainRes;

public sealed record BerryDto(
    string Name,
    int Size,
    int Smoothness) : DomainRes;
    


public static class Decode
{
    public static PokemonDto AsPokemon(this DomainRes res) =>
        res is PokemonDto p
            ? p
            : throw new InvalidOperationException($"Expected PokemonDto, got {res.GetType().Name}");

    public static BerryDto AsBerry(this DomainRes res) =>
        res is BerryDto b
            ? b
            : throw new InvalidOperationException($"Expected BerryDto, got {res.GetType().Name}");
}

public static class Runner
{
    public static async Task<Res> Execute<Req, ReqRes, Res>(
        FetchStep<Req, ReqRes, Res> step,
        Func<IReadOnlyList<Req>, Task<IReadOnlyList<ReqRes>>> fetch)
    {
        while (true)
        {
            switch (step)
            {
                case Done<Req, ReqRes, Res>(var value):
                    return value;

                case Blocked<Req, ReqRes, Res>(var requests, var continuation):
                    var results = await fetch(requests);
                    step = continuation(results);
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(step));
            }
        }
    }
}


public static class PokeApi
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("https://pokeapi.co/api/v2/")
    };

    public static async Task<IReadOnlyList<DomainRes>> Fetch(
        IReadOnlyList<DomainReq> requests)
    {
        var tasks = requests.Select(FetchOne).ToArray();
        return await Task.WhenAll(tasks);
    }

    private static async Task<DomainRes> FetchOne(DomainReq req) =>
        req switch
        {
            GetPokemon(var name) => await FetchPokemon(name),
            GetBerry(var name)   => await FetchBerry(name),
            _ => throw new ArgumentOutOfRangeException(nameof(req))
        };

    private static async Task<DomainRes> FetchPokemon(string name)
    {
        using var response = await Http.GetAsync($"pokemon/{name}/");
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        return new PokemonDto(
            root.GetProperty("name").GetString()!,
            root.GetProperty("height").GetInt32(),
            root.GetProperty("weight").GetInt32());
    }

    private static async Task<DomainRes> FetchBerry(string name)
    {
        using var response = await Http.GetAsync($"berry/{name}/");
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        return new BerryDto(
            root.GetProperty("name").GetString()!,
            root.GetProperty("size").GetInt32(),
            root.GetProperty("smoothness").GetInt32());
    }
}

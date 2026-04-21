using System;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Naxl.Demo;
using Naxl.Generated;

public static class PokeApiDemo
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("https://pokeapi.co/api/v2/")
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static Task<AbilityDto> FetchAbility(string getAbilityName) =>
        GetJson<AbilityDto>($"ability/{NormalizeSegment(getAbilityName)}");

    public static Task<PokemonSpeciesDto> FetchSpecies(string getSpeciesName) =>
        GetJson<PokemonSpeciesDto>($"pokemon-species/{NormalizeSegment(getSpeciesName)}");

    public static Task<Naxl.Demo.PokemonDto> FetchPokemon(string getPokemonName) =>
        GetJson<Naxl.Demo.PokemonDto>($"pokemon/{NormalizeSegment(getPokemonName)}");

    public static async Task<EvolutionChainDto> FetchEvolutionChain(PokemonSpeciesDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        ArgumentNullException.ThrowIfNull(dto.EvolutionChain);

        var url = dto.EvolutionChain.Url;
        if (string.IsNullOrWhiteSpace(url))
            throw new InvalidOperationException("Species DTO does not contain an evolution_chain.url.");

        // PokéAPI species includes an evolution_chain.url. Support both absolute URLs
        // and relative paths to keep this helper robust.
        if (Uri.TryCreate(url, UriKind.Absolute, out var absoluteUri))
        {
            return await GetJsonAbsolute<EvolutionChainDto>(absoluteUri).ConfigureAwait(false);
        }

        return await GetJson<EvolutionChainDto>(url).ConfigureAwait(false);
    }

    public static Task<TypeDto> FetchTypeInfo(string name) =>
        GetJson<TypeDto>($"type/{NormalizeSegment(name)}");

    private static async Task<T> GetJson<T>(string relativeOrAbsolutePath)
    {
        if (string.IsNullOrWhiteSpace(relativeOrAbsolutePath))
            throw new ArgumentException("Path must not be null or empty.", nameof(relativeOrAbsolutePath));
        Console.WriteLine($"Fetch '{relativeOrAbsolutePath}'...");
        using var response = await Http.GetAsync(relativeOrAbsolutePath).ConfigureAwait(false);
        await EnsureSuccess(response, relativeOrAbsolutePath).ConfigureAwait(false);
        await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        var result = await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions).ConfigureAwait(false);
        await Task.Delay(1000);
        Console.WriteLine($"Fetched {relativeOrAbsolutePath}.");
        return result ?? throw new InvalidOperationException(
            $"PokéAPI returned an empty or invalid payload for '{relativeOrAbsolutePath}'.");
    }

    private static async Task<T> GetJsonAbsolute<T>(Uri absoluteUri)
    {
        using var response = await Http.GetAsync(absoluteUri).ConfigureAwait(false);
        await EnsureSuccess(response, absoluteUri.ToString()).ConfigureAwait(false);

        await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        var result = await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions).ConfigureAwait(false);

        return result ?? throw new InvalidOperationException(
            $"PokéAPI returned an empty or invalid payload for '{absoluteUri}'.");
    }

    private static async Task EnsureSuccess(HttpResponseMessage response, string requestTarget)
    {
        if (response.IsSuccessStatusCode)
            return;

        var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

        throw new HttpRequestException(
            $"PokéAPI request failed for '{requestTarget}'. " +
            $"Status: {(int)response.StatusCode} {response.ReasonPhrase}. " +
            $"Body: {body}");
    }

    private static string NormalizeSegment(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Value must not be null or empty.", nameof(value));

        // PokéAPI resource names are slug-like.
        return value.Trim().ToLowerInvariant();
    }
}
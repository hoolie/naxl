using System.Text.Json.Serialization;

namespace Naxl.Demo.PokemonApi.Models;

public sealed record VerboseEffectDto(
    [property: JsonPropertyName("effect")] string? Effect,
    [property: JsonPropertyName("short_effect")]
    string? ShortEffect,
    [property: JsonPropertyName("flavor_text")]
    string? FlavorText,
    [property: JsonPropertyName("language")]
    NamedApiResourceDto Language);

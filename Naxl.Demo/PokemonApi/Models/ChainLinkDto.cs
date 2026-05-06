using System.Text.Json.Serialization;

namespace Naxl.Demo.PokemonApi.Models;

public sealed record ChainLinkDto(
    [property: JsonPropertyName("species")]
    NamedApiResourceDto Species,
    [property: JsonPropertyName("evolves_to")]
    IReadOnlyList<ChainLinkDto> EvolvesTo);

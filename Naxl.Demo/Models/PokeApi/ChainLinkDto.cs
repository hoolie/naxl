using System.Text.Json.Serialization;

namespace Naxl.Demo.Models.PokeApi;

public sealed record ChainLinkDto(
    [property: JsonPropertyName("species")]
    NamedApiResourceDto Species,
    [property: JsonPropertyName("evolves_to")]
    IReadOnlyList<ChainLinkDto> EvolvesTo);

using System.Text.Json.Serialization;

namespace Naxl.Demo.PokemonApi.Models;

public sealed record PokemonSpeciesDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("is_baby")]
    bool IsBaby,
    [property: JsonPropertyName("is_legendary")]
    bool IsLegendary,
    [property: JsonPropertyName("is_mythical")]
    bool IsMythical,
    [property: JsonPropertyName("generation")]
    NamedApiResourceDto Generation,
    [property: JsonPropertyName("evolution_chain")]
    ApiUrlReferenceDto EvolutionChain);

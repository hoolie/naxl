using System.Text.Json.Serialization;

namespace Naxl.Demo.Models.PokeApi;

public sealed record PokemonDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("abilities")]
    IReadOnlyList<PokemonAbilitySlotDto> Abilities,
    [property: JsonPropertyName("types")] IReadOnlyList<PokemonTypeSlotDto> Types);

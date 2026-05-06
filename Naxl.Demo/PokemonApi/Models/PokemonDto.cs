using System.Text.Json.Serialization;

namespace Naxl.Demo.PokemonApi.Models;

public sealed record PokemonDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("abilities")]
    IReadOnlyList<PokemonAbilitySlotDto> Abilities,
    [property: JsonPropertyName("types")] IReadOnlyList<PokemonTypeSlotDto> Types);

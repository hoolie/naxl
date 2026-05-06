using System.Text.Json.Serialization;

namespace Naxl.Demo.PokemonApi.Models;

public sealed record AbilityDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("effect_entries")]
    IReadOnlyList<VerboseEffectDto> EffectEntries,
    [property: JsonPropertyName("flavor_text_entries")]
    IReadOnlyList<VerboseEffectDto> FlavorTextEntries);

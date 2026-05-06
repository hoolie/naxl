using System.Text.Json.Serialization;

namespace Naxl.Demo.Models.PokeApi;

public sealed record PokemonAbilitySlotDto(
    [property: JsonPropertyName("slot")] int Slot,
    [property: JsonPropertyName("is_hidden")]
    bool IsHidden,
    [property: JsonPropertyName("ability")]
    NamedApiResourceDto Ability);

using System.Text.Json.Serialization;

namespace Naxl.Demo.PokemonApi.Models;

public sealed record TypeDamageRelationsDto(
    [property: JsonPropertyName("double_damage_to")]
    IReadOnlyList<NamedApiResourceDto> DoubleDamageTo,
    [property: JsonPropertyName("double_damage_from")]
    IReadOnlyList<NamedApiResourceDto> DoubleDamageFrom,
    [property: JsonPropertyName("half_damage_to")]
    IReadOnlyList<NamedApiResourceDto> HalfDamageTo,
    [property: JsonPropertyName("half_damage_from")]
    IReadOnlyList<NamedApiResourceDto> HalfDamageFrom,
    [property: JsonPropertyName("no_damage_to")]
    IReadOnlyList<NamedApiResourceDto> NoDamageTo,
    [property: JsonPropertyName("no_damage_from")]
    IReadOnlyList<NamedApiResourceDto> NoDamageFrom);

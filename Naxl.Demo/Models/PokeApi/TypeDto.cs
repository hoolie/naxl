using System.Text.Json.Serialization;

namespace Naxl.Demo.Models.PokeApi;

public sealed record TypeDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("damage_relations")]
    TypeDamageRelationsDto DamageRelations);

using System.Text.Json.Serialization;

namespace Naxl.Demo.Models.PokeApi;

public sealed record PokemonTypeSlotDto(
    [property: JsonPropertyName("slot")] int Slot,
    [property: JsonPropertyName("type")] NamedApiResourceDto Type);

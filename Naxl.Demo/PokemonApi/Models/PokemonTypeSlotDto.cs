using System.Text.Json.Serialization;

namespace Naxl.Demo.PokemonApi.Models;

public sealed record PokemonTypeSlotDto(
    [property: JsonPropertyName("slot")] int Slot,
    [property: JsonPropertyName("type")] NamedApiResourceDto Type);

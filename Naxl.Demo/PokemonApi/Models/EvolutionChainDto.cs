using System.Text.Json.Serialization;

namespace Naxl.Demo.PokemonApi.Models;

public sealed record EvolutionChainDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("chain")] ChainLinkDto Chain);

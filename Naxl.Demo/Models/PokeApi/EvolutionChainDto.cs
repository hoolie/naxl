using System.Text.Json.Serialization;

namespace Naxl.Demo.Models.PokeApi;

public sealed record EvolutionChainDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("chain")] ChainLinkDto Chain);

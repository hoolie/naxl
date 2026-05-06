using System.Text.Json.Serialization;

namespace Naxl.Demo.PokemonApi.Models;

public sealed record ApiUrlReferenceDto(
    [property: JsonPropertyName("url")] string Url);

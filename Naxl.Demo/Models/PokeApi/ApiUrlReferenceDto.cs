using System.Text.Json.Serialization;

namespace Naxl.Demo.Models.PokeApi;

public sealed record ApiUrlReferenceDto(
    [property: JsonPropertyName("url")] string Url);

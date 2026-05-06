namespace Naxl.Demo.Models;

public sealed record SpeciesFlags(
    bool IsBaby,
    bool IsLegendary,
    bool IsMythical,
    string? Generation);
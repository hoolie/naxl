namespace Naxl.Demo.Models;

public sealed record PokemonReportModel(
    string Name,
    int PokedexId,
    IReadOnlyList<string> Types,
    IReadOnlyList<AbilityReport> Abilities,
    SpeciesFlags Species,
    EvolutionChainReport EvolutionChain,
    TypeMatchupReport TypeMatchup);
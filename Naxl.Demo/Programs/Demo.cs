using Naxl.Core;
using Naxl.Demo.Models;
using Naxl.Demo.PokemonApi.Models;
using Naxl.Demo.Requests;

namespace Naxl.Demo.Programs;

public static partial class Demo
{
    static Fetch<PokemonDto> FetchPokemon(string name) => Fetch.Request(new GetPokemon(name));
    static Fetch<PokemonSpeciesDto> FetchSpecies(string name) => Fetch.Request(new GetSpecies(name));
    static Fetch<AbilityDto> FetchAbility(string name) => Fetch.Request(new GetAbility(name));
    static Fetch<TypeDto> FetchType(string name) => Fetch.Request(new GetTypeInfo(name));
    static Fetch<EvolutionChainDto> FetchEvolutionChain(PokemonSpeciesDto species) => Fetch.Request(new GetEvolutionChain(species));

    public static Fetch<PokemonReportModel> GetReport(string name) => Naxl.Core.Naxl.Do(name, name =>
        from pokemon in FetchPokemon(name)
        from species in FetchSpecies(name)
        from abilities in pokemon.Abilities
            .Select(p => p.Ability.Name)
            .Traverse(FetchAbility)
        from types in pokemon.Types
            .Select(p => p.Type.Name)
            .Traverse(FetchType)
        from chain in FetchEvolutionChain(species)
        select PokemonReport.BuildReport(pokemon, species, chain, abilities, types));
}

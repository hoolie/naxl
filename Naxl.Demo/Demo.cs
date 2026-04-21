using System.Collections.Generic;
using System.Text.Json.Serialization;
using Naxl.Core;

namespace Naxl.Demo;

public sealed record NamedApiResourceDto(
    string Name,
    string Url);

public sealed record PokemonDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("abilities")]
    IReadOnlyList<PokemonAbilitySlotDto> Abilities,
    [property: JsonPropertyName("types")] IReadOnlyList<PokemonTypeSlotDto> Types);

public sealed record PokemonAbilitySlotDto(
    [property: JsonPropertyName("slot")] int Slot,
    [property: JsonPropertyName("is_hidden")]
    bool IsHidden,
    [property: JsonPropertyName("ability")]
    NamedApiResourceDto Ability);

public sealed record PokemonTypeSlotDto(
    [property: JsonPropertyName("slot")] int Slot,
    [property: JsonPropertyName("type")] NamedApiResourceDto Type);

public sealed record PokemonSpeciesDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("is_baby")]
    bool IsBaby,
    [property: JsonPropertyName("is_legendary")]
    bool IsLegendary,
    [property: JsonPropertyName("is_mythical")]
    bool IsMythical,
    [property: JsonPropertyName("generation")]
    NamedApiResourceDto Generation,
    [property: JsonPropertyName("evolution_chain")]
    ApiUrlReferenceDto EvolutionChain);

public sealed record ApiUrlReferenceDto(
    [property: JsonPropertyName("url")] string Url);

public sealed record AbilityDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("effect_entries")]
    IReadOnlyList<VerboseEffectDto> EffectEntries,
    [property: JsonPropertyName("flavor_text_entries")]
    IReadOnlyList<VerboseEffectDto> FlavorTextEntries);

public sealed record VerboseEffectDto(
    [property: JsonPropertyName("effect")] string? Effect,
    [property: JsonPropertyName("short_effect")]
    string? ShortEffect,
    [property: JsonPropertyName("flavor_text")]
    string? FlavorText,
    [property: JsonPropertyName("language")]
    NamedApiResourceDto Language);

public sealed record TypeDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("damage_relations")]
    TypeDamageRelationsDto DamageRelations);

public sealed record TypeDamageRelationsDto(
    [property: JsonPropertyName("double_damage_to")]
    IReadOnlyList<NamedApiResourceDto> DoubleDamageTo,
    [property: JsonPropertyName("double_damage_from")]
    IReadOnlyList<NamedApiResourceDto> DoubleDamageFrom,
    [property: JsonPropertyName("half_damage_to")]
    IReadOnlyList<NamedApiResourceDto> HalfDamageTo,
    [property: JsonPropertyName("half_damage_from")]
    IReadOnlyList<NamedApiResourceDto> HalfDamageFrom,
    [property: JsonPropertyName("no_damage_to")]
    IReadOnlyList<NamedApiResourceDto> NoDamageTo,
    [property: JsonPropertyName("no_damage_from")]
    IReadOnlyList<NamedApiResourceDto> NoDamageFrom);

public sealed record EvolutionChainDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("chain")] ChainLinkDto Chain);

public sealed record ChainLinkDto(
    [property: JsonPropertyName("species")]
    NamedApiResourceDto Species,
    [property: JsonPropertyName("evolves_to")]
    IReadOnlyList<ChainLinkDto> EvolvesTo);

public sealed record GetPokemon(string Name) : IRequest<PokemonDto>;

public sealed record GetSpecies(string Name) : IRequest<PokemonSpeciesDto>;

public sealed record GetAbility(string Name) : IRequest<AbilityDto>;

public sealed record GetTypeInfo(string Name) : IRequest<TypeDto>;

public sealed record GetEvolutionChain(PokemonSpeciesDto dto) : IRequest<EvolutionChainDto>;


public static partial class Demo
{
    static Fetch<PokemonDto> FetchPokemon(string name) => Fetch.Request(new GetPokemon(name));
    static Fetch<PokemonSpeciesDto> FetchSpecies(string name) => Fetch.Request(new GetSpecies(name));
    static Fetch<AbilityDto> FetchAbility(string name) => Fetch.Request(new GetAbility(name));
    static Fetch<TypeDto> FetchType(string name) => Fetch.Request(new GetTypeInfo(name));
    static Fetch<EvolutionChainDto> FetchEvolutionChain(PokemonSpeciesDto species)  => Fetch.Request(new GetEvolutionChain(species));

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
        select PokemonReport.BuildReport(pokemon, species, chain, abilities, types))
        ;
}
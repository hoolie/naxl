using System;
using System.Collections.Generic;
using System.Linq;

namespace Naxl.Demo;

public sealed record PokemonReportModel(
    string Name,
    int PokedexId,
    IReadOnlyList<string> Types,
    IReadOnlyList<AbilityReport> Abilities,
    SpeciesFlags Species,
    EvolutionChainReport EvolutionChain,
    TypeMatchupReport TypeMatchup);

public sealed record AbilityReport(
    string Name,
    string Effect);

public sealed record SpeciesFlags(
    bool IsBaby,
    bool IsLegendary,
    bool IsMythical,
    string? Generation);

public sealed record EvolutionChainReport(
    IReadOnlyList<string> Stages);

public sealed record TypeMatchupReport(
    IReadOnlyList<string> DoubleDamageTo,
    IReadOnlyList<string> DoubleDamageFrom,
    IReadOnlyList<string> HalfDamageTo,
    IReadOnlyList<string> HalfDamageFrom,
    IReadOnlyList<string> NoDamageTo,
    IReadOnlyList<string> NoDamageFrom);



public static class PokemonReport
{
    public static PokemonReportModel BuildReport(
        Naxl.Demo.PokemonDto pokemon,
        PokemonSpeciesDto species,
        EvolutionChainDto evolutionChain,
        IReadOnlyList<AbilityDto> abilityDtos,
        IReadOnlyList<TypeDto> typeDtos)
    {
        if (pokemon is null) throw new ArgumentNullException(nameof(pokemon));
        if (species is null) throw new ArgumentNullException(nameof(species));
        if (evolutionChain is null) throw new ArgumentNullException(nameof(evolutionChain));
        if (abilityDtos is null) throw new ArgumentNullException(nameof(abilityDtos));
        if (typeDtos is null) throw new ArgumentNullException(nameof(typeDtos));

        var types = pokemon.Types
            .OrderBy(t => t.Slot)
            .Select(t => NormalizeName(t.Type.Name))
            .ToArray();

        var abilities = pokemon.Abilities
            .OrderBy(a => a.Slot)
            .Select(a =>
            {
                var abilityName = a.Ability.Name;

                var dto = abilityDtos.FirstOrDefault(x =>
                    string.Equals(x.Name, abilityName, StringComparison.OrdinalIgnoreCase));

                return new AbilityReport(
                    NormalizeName(abilityName),
                    ExtractEnglishAbilityEffect(dto) ?? "No effect text available.");
            })
            .ToArray();

        var evolutionStages = FlattenEvolutionChain(evolutionChain.Chain)
            .Select(NormalizeName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var matchup = BuildTypeMatchup(typeDtos);

        return new PokemonReportModel(
            Name: NormalizeName(pokemon.Name),
            PokedexId: pokemon.Id,
            Types: types,
            Abilities: abilities,
            Species: new SpeciesFlags(
                IsBaby: species.IsBaby,
                IsLegendary: species.IsLegendary,
                IsMythical: species.IsMythical,
                Generation: species.Generation is null ? null : NormalizeName(species.Generation.Name)),
            EvolutionChain: new EvolutionChainReport(evolutionStages),
            TypeMatchup: matchup);
    }

    private static string? ExtractEnglishAbilityEffect(AbilityDto? dto)
    {
        if (dto is null) return null;

        var entry =
            dto.EffectEntries.FirstOrDefault(x =>
                string.Equals(x.Language.Name, "en", StringComparison.OrdinalIgnoreCase))
            ?? dto.FlavorTextEntries.FirstOrDefault(x =>
                string.Equals(x.Language.Name, "en", StringComparison.OrdinalIgnoreCase));

        return entry?.ShortEffect
            ?? entry?.Effect
            ?? entry?.FlavorText?.Replace("\n", " ").Replace("\f", " ");
    }

    private static IReadOnlyList<string> FlattenEvolutionChain(ChainLinkDto root)
    {
        var result = new List<string>();
        Visit(root, result);
        return result;

        static void Visit(ChainLinkDto node, List<string> acc)
        {
            acc.Add(node.Species.Name);

            foreach (var child in node.EvolvesTo)
            {
                Visit(child, acc);
            }
        }
    }

    private static TypeMatchupReport BuildTypeMatchup(IReadOnlyList<TypeDto> typeDtos)
    {
        var doubleDamageTo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var doubleDamageFrom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var halfDamageTo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var halfDamageFrom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var noDamageTo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var noDamageFrom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var type in typeDtos)
        {
            foreach (var x in type.DamageRelations.DoubleDamageTo)
                doubleDamageTo.Add(NormalizeName(x.Name));

            foreach (var x in type.DamageRelations.DoubleDamageFrom)
                doubleDamageFrom.Add(NormalizeName(x.Name));

            foreach (var x in type.DamageRelations.HalfDamageTo)
                halfDamageTo.Add(NormalizeName(x.Name));

            foreach (var x in type.DamageRelations.HalfDamageFrom)
                halfDamageFrom.Add(NormalizeName(x.Name));

            foreach (var x in type.DamageRelations.NoDamageTo)
                noDamageTo.Add(NormalizeName(x.Name));

            foreach (var x in type.DamageRelations.NoDamageFrom)
                noDamageFrom.Add(NormalizeName(x.Name));
        }

        return new TypeMatchupReport(
            DoubleDamageTo: doubleDamageTo.OrderBy(x => x).ToArray(),
            DoubleDamageFrom: doubleDamageFrom.OrderBy(x => x).ToArray(),
            HalfDamageTo: halfDamageTo.OrderBy(x => x).ToArray(),
            HalfDamageFrom: halfDamageFrom.OrderBy(x => x).ToArray(),
            NoDamageTo: noDamageTo.OrderBy(x => x).ToArray(),
            NoDamageFrom: noDamageFrom.OrderBy(x => x).ToArray());
    }

    private static string NormalizeName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return value;

        var parts = value.Split('-', StringSplitOptions.RemoveEmptyEntries);

        return string.Join(" ", parts.Select(p =>
            char.ToUpperInvariant(p[0]) + p[1..].ToLowerInvariant()));
    }

        

    public static string Format(PokemonReportModel reportModel)
    {
        return
            $"""
             {reportModel.Name} #{reportModel.PokedexId}
             - Types: {string.Join(", ", reportModel.Types)}
             - Abilities:
             {string.Join(Environment.NewLine, reportModel.Abilities.Select(a => $"  - {a.Name}: {a.Effect}"))}
             - Species flags: baby={reportModel.Species.IsBaby}, legendary={reportModel.Species.IsLegendary}, mythical={reportModel.Species.IsMythical}, generation={reportModel.Species.Generation ?? "unknown"}
             - Evolution chain: {string.Join(" -> ", reportModel.EvolutionChain.Stages)}
             - Type matchup:
               - Double damage to: {FormatList(reportModel.TypeMatchup.DoubleDamageTo)}
               - Double damage from: {FormatList(reportModel.TypeMatchup.DoubleDamageFrom)}
               - Half damage to: {FormatList(reportModel.TypeMatchup.HalfDamageTo)}
               - Half damage from: {FormatList(reportModel.TypeMatchup.HalfDamageFrom)}
               - No damage to: {FormatList(reportModel.TypeMatchup.NoDamageTo)}
               - No damage from: {FormatList(reportModel.TypeMatchup.NoDamageFrom)}
             """;
    }

    private static string FormatList(IReadOnlyList<string> values) =>
        values.Count == 0 ? "-" : string.Join(", ", values);
    
}

namespace Naxl.Demo.Models;

public sealed record TypeMatchupReport(
    IReadOnlyList<string> DoubleDamageTo,
    IReadOnlyList<string> DoubleDamageFrom,
    IReadOnlyList<string> HalfDamageTo,
    IReadOnlyList<string> HalfDamageFrom,
    IReadOnlyList<string> NoDamageTo,
    IReadOnlyList<string> NoDamageFrom);
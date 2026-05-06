using Naxl.Core;
using Naxl.Demo.Models.PokeApi;

namespace Naxl.Demo.Requests;

public sealed record GetSpecies(string Name) : IRequest<PokemonSpeciesDto>;

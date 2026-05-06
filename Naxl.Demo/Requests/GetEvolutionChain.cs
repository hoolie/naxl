using Naxl.Core;
using Naxl.Demo.PokemonApi.Models;

namespace Naxl.Demo.Requests;

public sealed record GetEvolutionChain(PokemonSpeciesDto dto) : IRequest<EvolutionChainDto>;

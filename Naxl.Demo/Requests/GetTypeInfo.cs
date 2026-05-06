using Naxl.Core;
using Naxl.Demo.PokemonApi.Models;

namespace Naxl.Demo.Requests;

public sealed record GetTypeInfo(string Name) : IRequest<TypeDto>;

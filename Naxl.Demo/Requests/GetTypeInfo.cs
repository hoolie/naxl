using Naxl.Core;
using Naxl.Demo.Models.PokeApi;

namespace Naxl.Demo.Requests;

public sealed record GetTypeInfo(string Name) : IRequest<TypeDto>;

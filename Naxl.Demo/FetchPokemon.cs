using Naxl.Core;
using Naxl.Demo.Requests;

namespace Naxl.Demo;

public class RequestHandler : IRequestBatchHandler
{
    public Task ExecuteBatchAsync(IReadOnlyList<IRequest> requests, IRuntime runtime,
        CancellationToken cancellationToken = default) =>
        Task.WhenAll(requests.Select(req => req switch
        {
            GetAbility getAbility => PokeApiDemo.FetchAbility(getAbility.Name).Then(object (x) => x ),
            GetSpecies getSpecies => PokeApiDemo.FetchSpecies(getSpecies.Name).Then(object (x) => x ),
            GetPokemon getPokemon => PokeApiDemo.FetchPokemon(getPokemon.Name).Then(object (x) => x ),
            GetEvolutionChain getEvolutionChain => PokeApiDemo.FetchEvolutionChain(getEvolutionChain.dto).Then(object (x) => x ),
            GetTypeInfo getTypeInfo => PokeApiDemo.FetchTypeInfo(getTypeInfo.Name).Then(object (x) => x ),
            
            _ => throw new ArgumentOutOfRangeException(nameof(req))
        })).Then(res =>
        {
            foreach (var (req, resp) in requests.Zip(res))
            {
                runtime.Add(req,resp);
            }
        });
}
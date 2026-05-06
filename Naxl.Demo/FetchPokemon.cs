using Naxl.Core;
using Naxl.Demo.Requests;

namespace Naxl.Demo;

public class RequestHandler : IRequestBatchHandler
{
    public Task ExecuteBatchAsync(
        IReadOnlyList<IRequest> requests,
        IRuntime runtime,
        CancellationToken cancellationToken = default) =>
        Task.WhenAll(
            ExecuteBatch(requests, runtime, cancellationToken, PokeApiDemo.FetchAbility, static (GetAbility req) => req.Name),
            ExecuteBatch(requests, runtime, cancellationToken, PokeApiDemo.FetchSpecies, static (GetSpecies req) => req.Name),
            ExecuteBatch(requests, runtime, cancellationToken, PokeApiDemo.FetchPokemon, static (GetPokemon req) => req.Name),
            ExecuteBatch(requests, runtime, cancellationToken, PokeApiDemo.FetchEvolutionChain, static (GetEvolutionChain req) => req.dto),
            ExecuteBatch(requests, runtime, cancellationToken, PokeApiDemo.FetchTypeInfo, static (GetTypeInfo req) => req.Name));

    private static async Task ExecuteBatch<TRequest, TArg, TResponse>(
        IReadOnlyList<IRequest> requests,
        IRuntime runtime,
        CancellationToken cancellationToken,
        Func<TArg, Task<TResponse>> fetch,
        Func<TRequest, TArg> getArgument)
        where TRequest : class, IRequest<TResponse>
    {
        var batch = requests.OfType<TRequest>().ToArray();
        if (batch.Length == 0)
            return;

        var responses = await Task.WhenAll(batch.Select(async request =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await fetch(getArgument(request)).ConfigureAwait(false);
        })).ConfigureAwait(false);

        for (var i = 0; i < batch.Length; i++)
        {
            runtime.Add(batch[i], responses[i]!);
        }
    }
}

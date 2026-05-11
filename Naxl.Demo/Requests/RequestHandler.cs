using Naxl.Core;
using Naxl.Demo.PokemonApi;

namespace Naxl.Demo.Requests;

public class RequestHandler : IRequestBatchHandler
{
    public Task ExecuteBatchAsync(
        IReadOnlyList<IRequest> requests,
        IRequestCompletionSink completionSink,
        CancellationToken cancellationToken = default) =>
        Task.WhenAll(
            ExecuteBatch(requests, completionSink, cancellationToken, PokeApi.FetchAbility, static (GetAbility req) => req.Name),
            ExecuteBatch(requests, completionSink, cancellationToken, PokeApi.FetchSpecies, static (GetSpecies req) => req.Name),
            ExecuteBatch(requests, completionSink, cancellationToken, PokeApi.FetchPokemon, static (GetPokemon req) => req.Name),
            ExecuteBatch(requests, completionSink, cancellationToken, PokeApi.FetchEvolutionChain, static (GetEvolutionChain req) => req.dto),
            ExecuteBatch(requests, completionSink, cancellationToken, PokeApi.FetchTypeInfo, static (GetTypeInfo req) => req.Name));

    private static async Task ExecuteBatch<TRequest, TArg, TResponse>(
        IReadOnlyList<IRequest> requests,
        IRequestCompletionSink completionSink,
        CancellationToken cancellationToken,
        Func<TArg, Task<TResponse>> fetch,
        Func<TRequest, TArg> getArgument)
        where TRequest : class, IRequest<TResponse>
    {
        var batch = requests.OfType<TRequest>().ToArray();
        if (batch.Length == 0)
            return;

        await Task.WhenAll(batch.Select(async request =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                completionSink.Succeed(request, await fetch(getArgument(request)).ConfigureAwait(false));
            }
            catch (Exception ex)
            {
                completionSink.Fail(request, ex);
            }
        })).ConfigureAwait(false);
    }
}

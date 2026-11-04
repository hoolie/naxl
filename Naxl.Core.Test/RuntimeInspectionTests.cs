using System;
using System.Threading;
using System.Threading.Tasks;
using Naxl.Core;

namespace Naxl.Core.Test;

public class RuntimeInspectionTests
{
    private sealed record ValueRequest(string Key) : IRequest<string>;

    private sealed record FailingRequest(string Key) : IRequest<string>;

    [Test]
    public async Task Execute_ExposesSuccessCellThroughProvidedRuntime()
    {
        var runtime = new InMemoryRuntime();
        var program = Fetch.Request(new ValueRequest("a"));

        var result = await Runner.Execute(program, new Handler(), runtime: runtime);

        Assert.That(result, Is.EqualTo("a!"));
        Assert.That(runtime.Cells, Has.Count.EqualTo(1));
        Assert.That(runtime.Cells[0].Request, Is.EqualTo(new ValueRequest("a")));
        Assert.That(runtime.Cells[0].IsCompleted, Is.True);
        Assert.That(runtime.Cells[0].Result, Is.TypeOf<RequestSuccess>());
        Assert.That(((RequestSuccess)runtime.Cells[0].Result!).Value, Is.EqualTo("a!"));
    }

    [Test]
    public void Execute_ExposesFailureCellThroughProvidedRuntime()
    {
        var runtime = new InMemoryRuntime();
        var program = Fetch.Request(new FailingRequest("b"));

        Assert.ThrowsAsync<InvalidOperationException>(
            () => Runner.Execute(program, new Handler(), runtime: runtime));

        Assert.That(runtime.Cells, Has.Count.EqualTo(1));
        Assert.That(runtime.Cells[0].Result, Is.TypeOf<RequestFailure>());
        Assert.That(
            ((RequestFailure)runtime.Cells[0].Result!).Exception.Message,
            Is.EqualTo("boom"));
    }

    [Test]
    public async Task Execute_WithoutProvidedRuntime_StillWorks()
    {
        var program = Fetch.Request(new ValueRequest("c"));

        var result = await Runner.Execute(program, new Handler());

        Assert.That(result, Is.EqualTo("c!"));
    }

    private sealed class Handler : IRequestBatchHandler
    {
        public Task ExecuteBatchAsync(
            IReadOnlyList<IRequest> requests,
            IRequestCompletionSink completionSink,
            CancellationToken cancellationToken = default)
        {
            foreach (var request in requests)
            {
                switch (request)
                {
                    case ValueRequest valueRequest:
                        completionSink.Succeed(valueRequest, valueRequest.Key + "!");
                        break;
                    case FailingRequest failingRequest:
                        completionSink.Fail(failingRequest, new InvalidOperationException("boom"));
                        break;
                }
            }

            return Task.CompletedTask;
        }
    }
}

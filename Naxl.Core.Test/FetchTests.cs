using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Naxl.Core;
using Naxl.Core.Utils;

namespace Naxl.Core.Test;

public class FetchTests
{
    private static IRuntime EmptyRuntime => new InMemoryRuntime();

    private sealed record BrokenRequest(string Name) : IRequest<string>;
    private sealed record IntRequest(int Id) : IRequest<int>;
    private sealed record FirstRequest(string Name) : IRequest<string>;
    private sealed record SecondRequest(string Name) : IRequest<string>;
    private sealed record BlockingRequest(string Name) : IRequest<string>;

    [Test]
    public void Done_returns_value()
    {
        var fetch = Fetch.Done(42);
        var step = fetch(EmptyRuntime);
        Assert.That(step, Is.TypeOf<Done<int>>());
        Assert.That(((Done<int>)step).Value, Is.EqualTo(42));
    }

    [Test]
    public void Map_is_identity()
    {
        var fetch = Fetch.Done(1);
        var mapped = fetch.Map(x => x);
        var step = mapped(EmptyRuntime);
        Assert.That(((Done<int>)step).Value, Is.EqualTo(1));
    }

    [Test]
    public void Map_is_compositional()
    {
        var fetch = Fetch.Done(1);
        var f = (int x) => x + 1;
        var g = (int x) => x * 2;

        var composed = fetch.Map(f).Map(g);
        var direct = fetch.Map(x => g(f(x)));

        var composedStep = composed(EmptyRuntime);
        var directStep = direct(EmptyRuntime);

        Assert.That(composedStep, Is.EqualTo(directStep));
    }

    [Test]
    public void Bind_satisfies_left_identity()
    {
        Fetch<string> f(int i) => Fetch.Done(i.ToString());
        var fetch = Fetch.Done(1);
        var bound = fetch.Bind(f);

        var step = bound(EmptyRuntime);
        Assert.That(((Done<string>)step).Value, Is.EqualTo("1"));
    }

    [Test]
    public void Bind_satisfies_right_identity()
    {
        var fetch = Fetch.Done(1);
        var bound = fetch.Bind(Fetch.Done);

        var step = bound(EmptyRuntime);
        Assert.That(((Done<int>)step).Value, Is.EqualTo(1));
    }

    [Test]
    public void Bind_is_associative()
    {
        var fetch = Fetch.Done(1);
        Fetch<int> f(int i) => Fetch.Done(i + 1);
        Fetch<int> g(int i) => Fetch.Done(i * 2);

        var left = fetch.Bind(f).Bind(g);
        var right = fetch.Bind(x => f(x).Bind(g));

        var leftStep = left(EmptyRuntime);
        var rightStep = right(EmptyRuntime);

        Assert.That(leftStep, Is.EqualTo(rightStep));
    }

    [Test]
    public void Zip_is_functorial()
    {
        var a = Fetch.Done(1);
        var b = Fetch.Done(2);
        var zipped = a.Zip(b, (x, y) => x + y);

        var step = zipped(EmptyRuntime);
        Assert.That(((Done<int>)step).Value, Is.EqualTo(3));
    }

    [Test]
    public void Traverse_collects_results()
    {
        var items = new[] { 1, 2, 3 };
        var fetch = items.Traverse(x => Fetch.Done(x * 2));

        var step = fetch(EmptyRuntime);
        var results = ((Done<IReadOnlyList<int>>)step).Value;
        Assert.That(results, Is.EqualTo(new[] { 2, 4, 6 }));
    }

    [Test]
    public async Task Traverse_deduplicates_shared_blocked_requests()
    {
        var fetch = Enumerable.Range(0, 16)
            .Select(_ => Fetch.Request(new IntRequest(1)))
            .Traverse(request => request);

        var result = await Runner.Execute<IReadOnlyList<int>, int>(
            fetch,
            request => Task.FromResult(((IntRequest)request).Id));

        Assert.That(result, Is.EqualTo(Enumerable.Repeat(1, 16)));
    }

    [Test]
    public void Select_is_alias_for_Map()
    {
        var fetch = Fetch.Done(1);
        var mapped = fetch.Select(x => x.ToString());
        var step = mapped(EmptyRuntime);

        Assert.That(((Done<string>)step).Value, Is.EqualTo("1"));
    }

    [Test]
    public void Request_returns_Throw_when_runtime_contains_failure()
    {
        var runtime = new InMemoryRuntime();
        var request = new BrokenRequest("a");
        var exception = new InvalidOperationException("boom");
        runtime.Fail(request, exception);

        var step = Fetch.Request(request)(runtime);

        Assert.That(step, Is.EqualTo(new Throw<string>(exception)));
    }

    [Test]
    public void Bind_propagates_failed_requests()
    {
        var runtime = new InMemoryRuntime();
        var request = new BrokenRequest("a");
        var exception = new InvalidOperationException("boom");
        runtime.Fail(request, exception);

        var step = Fetch.Request(request)
            .Bind(Fetch.Done)(runtime);

        Assert.That(step, Is.EqualTo(new Throw<string>(exception)));
    }

    [Test]
    public void Catch_recovers_from_cached_failed_request()
    {
        var runtime = new InMemoryRuntime();
        var request = new BrokenRequest("a");
        var exception = new InvalidOperationException("boom");
        runtime.Fail(request, exception);

        var step = Fetch.Request(request)
            .Catch<string, InvalidOperationException>(_ => Fetch.Done("fallback"))(runtime);

        Assert.That(step, Is.EqualTo(new Done<string>("fallback")));
    }

    [Test]
    public void Catch_recovers_when_blocked_request_later_fails()
    {
        var runtime = new InMemoryRuntime();
        var request = new BrokenRequest("a");
        var exception = new InvalidOperationException("boom");

        var step = Fetch.Request(request)
            .Catch<string, InvalidOperationException>(_ => Fetch.Done("fallback"))(runtime);

        Assert.That(step, Is.TypeOf<Blocked<string>>());

        runtime.Fail(request, exception);

        var resumed = ((Blocked<string>)step).Requests[0].Continuation.Resume();

        Assert.That(resumed, Is.EqualTo(new Done<string>("fallback")));
    }

    [Test]
    public void Try_captures_failed_request_as_result()
    {
        var runtime = new InMemoryRuntime();
        var request = new BrokenRequest("a");
        var exception = new InvalidOperationException("boom");
        runtime.Fail(request, exception);

        var step = Fetch.Request(request).Try()(runtime);

        Assert.That(step, Is.EqualTo(new Done<Result<string, Exception>>(new Failure<string, Exception>(exception))));
    }

    [Test]
    public async Task Execute_throws_cached_request_failure()
    {
        var request = new BrokenRequest("a");
        var exception = new InvalidOperationException("boom");

        var thrown = Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await Runner.Execute<string, string>(
                Fetch.Request(request),
                req => Equals(req, request)
                    ? Task.FromException<string>(exception)
                    : Task.FromResult(string.Empty)));

        Assert.That(thrown, Is.SameAs(exception));
    }

    [Test]
    public async Task Execute_returns_fallback_when_Catch_handles_failed_request()
    {
        var request = new BrokenRequest("a");
        var exception = new InvalidOperationException("boom");

        var result = await Runner.Execute<string, string>(
            Fetch.Request(request)
                .Catch<string, InvalidOperationException>(_ => Fetch.Done("fallback")),
            req => Equals(req, request)
                ? Task.FromException<string>(exception)
                : Task.FromResult(string.Empty));

        Assert.That(result, Is.EqualTo("fallback"));
    }

    [Test]
    public async Task InMemoryRuntime_handles_concurrent_completions()
    {
        var runtime = new InMemoryRuntime();
        var requests = Enumerable.Range(0, 200)
            .Select(id => new IntRequest(id))
            .ToArray();

        foreach (var request in requests)
            runtime.GetOrAdd(request);

        await Task.WhenAll(requests.Select(async request =>
        {
            await Task.Yield();
            runtime.Succeed(request, request.Id);
        }));

        var completions = Enumerable.Range(0, requests.Length)
            .Select(_ => runtime.TakeCompleted())
            .OfType<Some<RequestCompletion>>()
            .ToArray();

        Assert.That(completions, Has.Length.EqualTo(requests.Length));
        Assert.That(completions.Select(completion => completion.Value.Request), Is.EquivalentTo(requests));
        Assert.That(runtime.TakeCompleted(), Is.TypeOf<None<RequestCompletion>>());
    }

    [Test]
    public async Task Execute_continues_when_individual_request_results_arrive()
    {
        var handler = new StreamingBatchHandler();

        var program =
            Fetch.Request(new FirstRequest("first"))
                .Bind(first => Fetch.Request(new SecondRequest(first + "-next")))
                .Zip(Fetch.Request(new BlockingRequest("blocker")), (second, _) => second);

        var execution = Runner.Execute(program, handler);

        await handler.SecondRequestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(execution.IsCompleted, Is.False);

        handler.ReleaseBlockingRequest.TrySetResult();

        var result = await execution;
        Assert.That(result, Is.EqualTo("done:first-next"));
    }

    private sealed class StreamingBatchHandler : IRequestBatchHandler
    {
        public TaskCompletionSource ReleaseBlockingRequest { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource SecondRequestStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task ExecuteBatchAsync(
            IReadOnlyList<IRequest> requests,
            IRequestCompletionSink completionSink,
            CancellationToken cancellationToken = default) =>
            Task.WhenAll(requests.Select(async request =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                switch (request)
                {
                    case FirstRequest first:
                        completionSink.Succeed(first, first.Name);
                        break;
                    case SecondRequest second:
                        SecondRequestStarted.TrySetResult();
                        completionSink.Succeed(second, "done:" + second.Name);
                        break;
                    case BlockingRequest blocking:
                        await ReleaseBlockingRequest.Task.WaitAsync(cancellationToken);
                        completionSink.Succeed(blocking, blocking.Name);
                        break;
                    default:
                        throw new InvalidOperationException($"Unknown request '{request.GetType().Name}'.");
                }
            }));
    }
}

public class ZipPerformanceTests
{
    private sealed record IntRequest(int Id) : IRequest<int>;

    [Test]
    public async Task Traverse_shared_dependencies_do_not_explode()
    {
        Fetch<int> Branch(int i) =>
            from shared in Fetch.Request(new IntRequest(1))
            from dependent in Fetch.Request(new IntRequest(shared + 1))
            from unique in Fetch.Request(new IntRequest(100 + i))
            select shared + dependent + unique;

        var fetch = Enumerable.Range(0, 11).Select(Branch).Traverse(x => x);

        var snapshots = 0;
        var result = await Runner.Execute<IReadOnlyList<int>, int>(
            fetch,
            request => Task.FromResult(((IntRequest)request).Id),
            _ =>
            {
                if (++snapshots > 10_000)
                    throw new InvalidOperationException($"Too many snapshots: {snapshots}");
            });

        Assert.That(result, Has.Count.EqualTo(11));
    }
}

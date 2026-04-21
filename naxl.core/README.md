# naxl.core

`naxl.core` is the minimal runtime at the center of the Naxl solution. It models remote work as a fetch program, accumulates blocked requests, and executes them in rounds until a final value is produced.

The design is inspired by Haxl-style data fetching:

- describe data access as a pure program
- suspend when data is missing
- collect pending requests
- execute them in batches
- continue evaluation from the stored results

This project provides the core abstractions that the demo and generator build on top of.

## What is in this file

`Naxl.cs` contains almost the entire runtime surface:

- `OptimizeAttribute` — marker used by the optimization/generator pipeline (current implementation)
- `Naxl.Do` — entry point for building a fetch program (should replace the OptimizeAttribute)
- `IRequest<TResponse>` / `IRequest` — request markers
- `IRuntime` / `Runtime` — request result store
- `FetchStep<T>` — one observable step of evaluation
- `Blocked<T>` / `Done<T>` — the two execution states
- `Fetch<T>` — the fetch program delegate
- `Fetch.Request` / `Fetch.Done` — primitive constructors
- `FetchExt` — combinators and LINQ support
- `IRequestBatchHandler` — abstraction for request execution
- `Runner.Execute` — the runtime loop

## Core model

A `Fetch<T>` is not the same as `Task<T>`.

A `Task<T>` usually represents work that is already running or ready to run. A `Fetch<T>` represents a computation that can be *inspected*. When the computation needs external data, it yields a `Blocked<T>` value containing the missing requests and a continuation. When all required data is already available, it yields `Done<T>`.

Conceptually:

```csharp
Fetch<T> : Runtime -> FetchStep<T>
```

That gives the runtime a chance to:

- see which requests are missing
- deduplicate them
- batch them
- store results in the runtime cache
- resume the suspended computation

## Main abstractions

### Requests

Requests are identified by user-defined types implementing `IRequest<TResponse>`.

```csharp
public sealed record GetUser(int Id) : IRequest<UserDto>;
```

The runtime itself does not know how to execute a request. It only knows how to collect, cache, and resume around them.

### Runtime

`Runtime` is an in-memory result store keyed by requests.

When a request has already been resolved, `Fetch.Request` can complete immediately from the cache. Otherwise it produces a blocked step.

### Fetch steps

A fetch program is evaluated one step at a time:

- `Done<T>` means the computation has finished
- `Blocked<T>` means the computation needs one or more requests to be executed before it can continue

This separation is what makes batching possible.

## Primitive operations

### `Fetch.Request`

Creates a fetch program for one request.

Behavior:

- if the runtime already contains the request result, return `Done<T>`
- otherwise return `Blocked<T>` with that request and a continuation that expects the result to be present later

### `Fetch.Done`

Lifts a pure value into a completed fetch program.

## Combinators

The `FetchExt` type contains the main combinators.

### `Map`

Transforms the result of a fetch without changing its request structure.

### `Bind`

Sequential composition. The second fetch may depend on the result of the first.

### `Zip`

Applicative composition. Both fetches are inspected against the same runtime, so blocked requests from each side can be accumulated into the same round.

This is the operation that makes parallel request discovery possible.

### `Select` / `SelectMany`

LINQ support over `Fetch<T>`.

This lets you write fetch programs using query syntax.

### `Traverse`

Traverses a sequence, turns each element into a `Fetch<T>`, and accumulates the results into a single `Fetch<IReadOnlyList<T>>`.

Conceptually:

```text
IEnumerable<TIn> -> (TIn -> Fetch<TOut>) -> Fetch<IReadOnlyList<TOut>>
```

It is implemented in terms of `Zip`, so it preserves applicative structure.

## Execution

`Runner.Execute` contains the evaluation loop.

High-level algorithm:

1. Start the program with a fresh `Runtime`
2. Inspect the current `FetchStep<T>`
3. If it is `Done<T>`, return the value
4. If it is `Blocked<T>`, identify the unresolved requests
5. Execute those requests through a handler
6. Store the results in the runtime
7. Resume the continuation
8. Repeat until complete


## Design notes

This core runtime is intentionally small.

A few important properties of the current implementation:

- results are cached in-memory for the duration of one execution
- `Zip` combines blocked requests from both branches
- `Runner.Execute` deduplicates requests before batch execution in the batch-handler overload
- `Traverse` accumulates results in source order
- the runtime is mutable, but the fetch program itself is represented functionally

## Relationship to the generator

`naxl.core` gives you the runtime semantics.

`Naxl.Generator` is responsible for analyzing query syntax and finding places where monadic-looking code can safely be rendered with applicative structure. That matters because `Zip` can discover more requests in the same round than `Bind` when computations are independent.

In other words:

- the core runtime makes batching *possible*
- the generator makes more batching opportunities *visible*

## Limitations and next steps

As it stands, the file is a compact prototype. Likely future improvements include:

- stronger diagnostics when continuations resume without expected results
- better typing around heterogeneous request sets
- runtime instrumentation for request rounds and cache hits
- richer batching strategies
- broader tests for LINQ translation and dependency-sensitive composition

## Build

From the repository root:

```bash
dotnet build
```

## Related projects in the solution

- `naxl.core` — runtime and core abstractions
- `Naxl.Generator` — source generator for ApplicativeDo-style rewrites
- `Naxl.Demo` — Pokémon API example using the runtime
- `Naxl.Generator.Test` — tests for generator behavior

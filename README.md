
# Naxl

Naxl is an experimental C# implementation of a Haxl-inspired fetch runtime with an `ApplicativeDo`-style optimization pipeline.

It is built around two ideas:

- **batched and deduplicated data fetching**
- **recovering applicative parallelism from query-syntax code that looks monadic**

The project contains:

- a small runtime in `naxl.core`
- a source generator in `Naxl.Generator`
- a demo in `Naxl.Demo` using the Pokémon API
- a test project in `Naxl.Generator.Test`

## Motivation

In ordinary `async` / `Task` code, the structure of a computation is often lost too early. Once everything is expressed as sequential binds, it becomes hard to see which requests are actually independent.

Naxl explores a different approach:

- represent remote work as a fetch program
- collect requests before executing them
- batch and deduplicate identical requests
- analyze query-syntax dependencies
- turn independent clauses into applicative composition

That makes it possible to write code in a direct style while still preserving opportunities for parallelism and request coalescing.

## TODO

- [x] fetch variables from external scope 
- [x] create interceptor
- [x] parallelize continuations
- [x] Add code as partial to keep context access
- [x] Replace Optimize Marker with `Haxl.Do(_expression_)` 
- [ ] cleanup code
- [ ] support failing fetches
- [ ] continue blocked fetches when individual request results arrive instead of waiting for the full batch
- [ ] add Roslyn warnings when `Naxl.Do(...)` arguments do not match the supported shape
- [ ] support `Naxl.Do(...)` with more than one parameter
- [ ] add warnings for unsupported query clauses
- [ ] fix Roslyn/analyzer version mismatch
- [ ] fix remaining nullable warnings
- [ ] replace generator hard failures with Roslyn diagnostics where appropriate
- [ ] expand supported query shapes
- [ ] add end-to-end tests for invalid `Naxl.Do(...)` shapes

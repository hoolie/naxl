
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
- [ ] Add code as partial to keep context access
- [ ] Replace Optimize Marker with `Haxl.Do(_expression_)` 
- [ ] cleanup code
- [ ] 

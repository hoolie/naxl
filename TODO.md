# Release-readiness TODO

## Before the first public release

- [ ] Decide whether the first release is an experimental preview or a supported library, and state the stability/support expectations.
- [ ] Add a consumer-focused quick start to the root README with NuGet installation, a complete runtime example, and generator usage.
- [ ] Document supported query shapes, generator limitations, and unsupported `Naxl.Do(...)` forms.
- [ ] Add a generator-specific README and package that file as the generator package readme.
- [ ] Update `naxl.core/README.md` to match the current public API and remove stale `OptimizeAttribute`/prototype guidance.
- [ ] Complete NuGet metadata for both packages (repository/project URLs, tags, and license expression/file).
- [ ] Document supported .NET SDK, compiler, and Roslyn versions for the generator.
- [ ] Build a clean sample consumer using NuGet package references only; verify runtime and analyzer behavior from the packed packages.
- [ ] Add CI to restore, build, and test the solution, and validate package contents and the sample consumer.
- [ ] Define package versioning and a tagged-release publishing process for both packages.
- [ ] Add end-to-end tests for invalid `Naxl.Do(...)` shapes and supported query-shape boundaries.

## Useful follow-ups

- [ ] Document generator diagnostic IDs, messages, and remediation.
- [ ] Add XML documentation for intended public API members and verify the generated API docs.
- [ ] Add a compatibility table and explain how to inspect generated source.

# Testing

Guidelines for the .NET tests of the Hector libraries. No frontend, no CI pipeline in the repo.

## The fundamental rule

**Test behaviours well; 100% code coverage is not a goal.**

- A test pins down an observable behaviour: what the caller sees (a result, a thrown exception, a file produced, a row saved), not how the code gets there.
- Cover each behaviour with its edge cases and failure paths (invalid input, empty set, conflicting data), not just the happy path.
- Write a test for a behaviour, never for a coverage number: trivial code (plain DTOs, pass-through wiring) needs none, and asserts stay on outcomes, not on implementation details (private calls, call order, internal state) unless that is the behaviour.
- A test that breaks on a refactor that keeps the behaviour is a bad test: rewrite it against the behaviour.

## Stack

- xUnit with FluentAssertions for every assertion: `actual.Should()...`, never `Assert.*`. `FluentAssertions.Analyzers` is referenced and flags misuse.
- NSubstitute for dependencies (interfaces such as `IAsyncDao`, factories, gateways) when a test needs to isolate the class under test. Verify calls (`Received`) only when the call is the behaviour.

## Projects

- One test project per library: `src/Hector.<Lib>.Tests` tests `Hector.<Lib>` and references only it (plus the packages its tests need), so an undeclared dependency on another library breaks the build. Exception: a provider test project may also reference its fixture package (`Hector.Testing.Fixtures.<Provider>`) and a test suite shared by the providers.
- Every test project is SDK-style and targets `net10.0`, like the libraries. There is no separate .NET Framework test project.
- Packages and common properties live in one shared props file (`src/Hector.Tests.props`) imported by each test csproj, which stays minimal. Package versions are managed centrally in `src/Directory.Packages.props`.
- Run one library with `dotnet test src/Hector.<Lib>.Tests`, everything with `dotnet test` from `src`.

- Shared test utilities (test doubles, xUnit helpers, trait constants) go in `Hector.Testing`, which every test project references through `Hector.Tests.props`, instead of being copied across test projects.

## Unit and integration

- **Unit** (default): hermetic, no external I/O (no database, network, Docker, credentials). A per-test temp folder is the one exception. Isolate infrastructure behind an NSubstitute substitute and write a unit test; integration is the fallback.
- **Integration**: needs a real database, service or credential. It lives in the same test project as the unit tests, in an `IntegrationTests/` folder (`<Class>IntegrationTests`), and the class carries `[Trait(TestTraits.Category, TestTraits.Categories.Integration)]` (from `Hector.Testing`).
- Unit tests carry no trait: an unmarked test is a unit test. xUnit traits are multi-valued, so an assembly-wide `Unit` trait would also match the integration classes.
- Select with the trait filter (xunit.v3 on Microsoft.Testing.Platform): `dotnet test --filter-not-trait "Category=Integration" --filter-not-trait "Category=KnownBug"` runs the unit tests without the known bugs (the default suite, always green), `--filter-trait "Category=Integration"` only the integration ones, `--filter-trait "Category=KnownBug"` only the known bugs.
- No skip when the infrastructure is unreachable: the test fails.

## Red tests

A test that finds a bug stays in the suite, marked, until the bug is fixed.

- A test always asserts the **expected** behaviour, never today's wrong one.
- When it fails, it stays red, carries `[Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]` and a comment with the card number.
- One card per **cause**, opened when a red test confirms it, not from reading the code. Tests failing for the same cause name the same card. Cards follow [docs/agents/board.md](../agents/board.md): type `Bug`, `area/*` labels.
- Whoever fixes the bug removes the trait in the same commit.
- A test fails for its own reason only: arrange and verify without going through the member under test or another one that can fail.
- A case that fails is its own test method, not a row of a theory whose other rows pass.
- **Exception**: a bug that kills the process would hide the result of every other test. That test uses `Skip` with the link to the card.

## Writing tests

- Layout: folders mirror the library under test, one class per class or feature under test, namespaces follow the folders.
- Method names: `Method_Scenario_Expected` (e.g. `Parse_EmptyInput_ReturnsEmptyArray`).
- Exceptions: `act.Should().Throw<TException>()` / `ThrowAsync<TException>()`, asserting the type and, when it is the behaviour, the message.
- Collections and objects: assert the whole shape with `BeEquivalentTo` instead of field-by-field `Be` when the shape is the behaviour.
- Files and other external resources a test creates live in a per-test temp folder, deleted on dispose.

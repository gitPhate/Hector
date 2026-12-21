# 04. Hector.DependencyInjection

Tests: `src/Hector.DependencyInjection.Tests` (does not exist yet).

## Verdict

The library has no tests and no test project. `OptionsDIExtensions` is the only class with behaviour;
the review found **four bugs** in it. Bug 1 was confirmed by running a test against the current code;
bugs 2 to 4 come from reading the code.

## Bugs to fix

Each one is fixed together with the tests that expose it.

| # | Where | Behaviour today | Expected |
|---|---|---|---|
| 1 | `AddSingletonOption<TService, TImplementation>` ([#44](https://github.com/gitPhate/Hector/issues/44)) | `AddSingleton` infers its type argument from the factory's return type, so the option is registered as `TImplementation`; `TService` is never registered and resolves to `null` | The option is registered as `TService`: `AddSingleton<TService>(provider => provider.GetRequiredOption<TImplementation>(sectionName))`. |
| 2 | `GetOption<T>(IServiceProvider)` ([#45](https://github.com/gitPhate/Hector/issues/45)), and through it `GetRequiredOption<T>(IServiceProvider)` and both `AddSingletonOption` overloads | `GetService<IConfiguration>()!`: with no `IConfiguration` registered, a `NullReferenceException` | `GetRequiredService<IConfiguration>()`: `InvalidOperationException` from the container, naming the missing service. |
| 3 | `GetRequiredOption<T>`, missing section ([#46](https://github.com/gitPhate/Hector/issues/46)) | `ArgumentNullException` with the section name as `ParamName`, which reads as a caller bug | `InvalidOperationException("Configuration section '<name>' is missing or empty.")` (see *Decisions*). |
| 4 | `GetRequiredOption<T>` with a value type `T` (`int`, `TimeSpan`) ([#47](https://github.com/gitPhate/Hector/issues/47)) | `T?` on an unconstrained `T` is `T`, so the null check never fires: a missing section gives `default` (`0`) instead of throwing | Throws as in bug 3 when the section does not exist, for every `T` (see *Decisions*). |

## Missing coverage

Behaviours to pin. Each `GetOption`/`GetRequiredOption` behaviour holds for both the `IConfiguration`
and the `IServiceProvider` overloads.

| Area | Behaviours to cover |
|---|---|
| `GetOption<T>` | No section name: binds the section named after `typeof(T).Name`. Explicit section name: binds that section. Blank section name (`""`, `"  "`): falls back to the type name. Missing section: `null` for a class, `default` for a value type. |
| `GetOption<T>(IServiceProvider)` | Provider without `IConfiguration`: `InvalidOperationException` (bug 2). |
| `GetRequiredOption<T>` | Existing section: returns the bound object. Existing scalar section (`int`): returns its value. Missing section, class or value type: `InvalidOperationException` whose message names the section, both the explicit name and the one inferred from the type (bugs 3, 4). |
| `AddSingletonOption<T>` | Resolves the option bound from configuration. Resolved twice: same instance. Missing section: registration succeeds, resolving throws `InvalidOperationException` (the read is lazy). |
| `AddSingletonOption<TService, TImplementation>` | Resolving `TService` returns the bound `TImplementation` instance (bug 1). |

`TypedWrapper<T>` and its 2-4 type-parameter variants get **no tests**: they only hold a value, and the
extra type parameters exist to tell DI registrations apart, with no behaviour of their own (trivial code,
see `testing.md`).

## Test project

- `src/Hector.DependencyInjection.Tests`, importing `Hector.Tests.props`, referencing only
  `Hector.DependencyInjection`, added to `Hector.slnx` under `/Tests/`.
- Tests use a real in-memory configuration (`ConfigurationBuilder().AddInMemoryCollection`) and a real
  `ServiceCollection`, not NSubstitute substitutes: both are hermetic, and they exercise the real binding
  (`Get<T>`, `Exists()`) instead of a simulated one. This needs `Microsoft.Extensions.Configuration` and
  `Microsoft.Extensions.DependencyInjection` (11.0.1) in `Directory.Packages.props`, referenced by the
  test project only.

## Decisions

- **`AddSingletonOption<TService, TImplementation>`** is fixed, not removed: the signature is useful to
  expose an option behind an interface, and removing it would be a breaking change.
- **Missing `IConfiguration`**: `GetRequiredService` instead of a custom exception. The test asserts the
  exception type only; the message belongs to the container.
- **Missing section exception**: `InvalidOperationException` with the section name in the message, the
  same type the container throws for bug 2, so callers handle one type. The test asserts type and message.
  Breaking only for callers catching `ArgumentNullException`; none in the repo (the `Hector.Data.*`
  `DIExtensions` let it propagate).
- **"Required" means the section exists**: `GetRequiredOption` checks `section.Exists()` before binding,
  which works for every `T` without changing the signature (no `where T : class`, so scalars such as
  `GetRequiredOption<int>("Port")` stay possible). A section that exists but binds to `null` still throws.
  `GetOption` is unchanged and returns `default` for a missing section.

## Acceptance criteria

- The test project exists as described in *Test project*.
- Every behaviour in *Missing coverage* has a test.
- Bugs 1 to 4 are fixed, each in the same commit as the tests that expose it; bugs 1 to 4 close #44 to #47.
- `dotnet test src/Hector.DependencyInjection.Tests` is green.

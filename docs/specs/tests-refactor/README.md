# Tests refactor: review of the existing tests, library by library

## Purpose

The existing tests were written before the rules in [docs/architecture/testing.md](../../architecture/testing.md).
This spec records the result of reviewing them against those rules, and defines what each library's
test suite must cover and fix. The most important rule: **test behaviours, not code**. Coverage is not
a goal.

## Method

For each library, in this order:

1. Read the library code and its tests.
2. List the **behaviours** the library offers, each with edge cases and failure paths.
3. Mark each behaviour as covered, missing, or covered by a weak test.
4. Record the **bugs** the missing tests would catch, and the **open decisions** (behaviours that look
   wrong but are a product call).

A test is **weak** when it:

- asserts a side effect instead of the outcome (`NotBeNull`, `Length > 0`, "the order changed");
- can pass for the wrong reason (ignores an argument it is supposed to check, only positive cases);
- bundles several behaviours in one method, so a failure does not say which one broke;
- is not deterministic (random output, machine-dependent input such as `C:\` or the OS process list);
- breaks the layout rule (one test class per class under test, `Method_Scenario_Expected` names).

A weak test is rewritten against the behaviour, not patched.

## Rules for the work

- A bug found by a new test is fixed **in the same change** as the test, so the suite stays green.
  A behaviour that looks wrong but may be intended is **not** pinned by a test and is not changed:
  it goes in the *Open decisions* list of the library file and is decided separately.
- Source changes stay minimal and tied to a finding.
- One commit per test class, together with the source change it needs.

## Libraries

| Library | Spec | State of the analysis |
|---|---|---|
| `Hector` | [01-hector.md](01-hector.md) | Done |
| `Hector.Json`, `Hector.Reflection` | | To analyse (smallest, next) |
| `Hector.Data` and providers | | To analyse |
| `Hector.Excel` | | To analyse |
| Other libraries under `src/` | | To analyse |

Each remaining library gets its own numbered file with the same structure as `01-hector.md`.

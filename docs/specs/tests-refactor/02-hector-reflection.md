# 02. Hector.Reflection

Tests: `src/Hector.Reflection.Tests`.

## Verdict

Every public class has at least one test, but almost only on the happy path, and many tests are weak:
several bundle unrelated behaviours, some assert counts or `NotBeNull` instead of the result, one is a
timing benchmark. All tests for five classes live in a single file. The review found **seven bugs**,
confirmed with throw-away probe tests, none exposed by the existing suite.

## Bugs to fix

Each one is fixed together with the tests that expose it.

| # | Where | Behaviour today | Expected |
|---|---|---|---|
| 1 | `ReflectionExtensionMethods.ToEntity` with `typesMap` | `typesMap[t]` returns the converter instead of calling it, so the delegate itself is assigned (`InvalidCastException`); a type missing from the map throws `KeyNotFoundException` | Call the mapped converter on the cell; fall back to `ConvertTo` for types not in the map |
| 2 | `ToEntity` with a `DBNull` cell | `ConvertTo` throws `ArgumentNullException`, so any row with a NULL column fails | A `DBNull` cell sets a nullable or reference property to `null` |
| 3 | `PropertiesComparer.CompareProperties` with `useUnderlyingTypeForNullables: false` | The `R` member type is taken from `TMember.Type`, so `int?` vs `int` with the same value returns `true` | Use `RMember.Type`: `int?` vs `int` returns `false` |
| 4 | `CopyPropertyValues` with names that differ only in case (`Drug` → `drug`) | The destination lookup is case-insensitive, but the write uses the source name: `ArgumentOutOfRangeException` | Write with the destination member name |
| 5 | `CopyPropertyValues` with a `null` source value into a non-nullable destination (`int?` → `int`) | Falls back to the default of the **source** type (`null`): `NullReferenceException` | Fall back to the default of the destination type |
| 6 | `CopyPropertyValues` with get-only properties | Checks `CanWrite` on the source and never on the destination: a get-only source property is skipped, a get-only destination property throws | Require `CanRead` on the source and `CanWrite` on the destination |
| 7 | `ObjectActivator.CreateInstance` / `CreateDynamicConstructor` with `null` for a `Nullable<T>` parameter | The IL unwraps `.Value` and re-wraps it: `InvalidOperationException` ("Nullable object must have a value") | Pass the argument through as-is, so `null` reaches the constructor |

## Missing coverage

| Area | Behaviours to cover |
|---|---|
| `ReflectionExtensionMethods.GetPropertyInfoList` | No exclusions, an excluded name that does not exist, `null` exclusions, case-insensitive exclusion (see *Decided*). |
| `GetUnorderedPropertyList` | The `obj` and `TypeAccessor` overloads (the `obj` overload uses the runtime type), case-insensitive exclusion. |
| `GetTypeHierarchy` | Exact order (base first, `object` left out) on three levels; `typeof(object)`; an interface. |
| `GetHierarchicalOrderedPropertyList` | Three-level hierarchy (grandparent, parent, own), no exclusions, case-insensitive exclusion (see *Decided*). |
| `GetPropertyValues` | Explicit `propertyList`, exclusion applied also to an explicit list, case-insensitive exclusion, `null` values. |
| Attributes | `HasAttribute` (`Type` and `Type, Type` overloads, `inherit` true/false), `HasAttribute` on `PropertyInfo` (negative case), `HasPropertyAttribute` negative case, `GetAttributeOfType` on `Type` and `FieldInfo` and the missing-attribute case (`null`), `GetAllAttributesOfType` (several instances with `AllowMultiple`, none). |
| `ToEntityList` / `ToEntity` | `DataTable` and `IEnumerable<DataRow>` overloads, empty table, case-insensitive column names by default, custom `propertyNameComparer`, `propertyNamesMap`, unknown column ignored or `ArgumentException` with `throwIfPropertyNotFound`, cell conversion (`long` column into `int` property), `typesMap` (bug 1), `DBNull` into a nullable property (bug 2) and into a non-nullable value type, struct entities (see *Decided*). |
| `CopyPropertyValues` | `null` source or destination is a no-op, string conversion in both directions (`int` → `string`, `"5"` → `int`), case-insensitive names (bug 4), `null` into non-nullable (bug 5), get-only properties (bug 6), explicit accessors, properties missing on the destination left alone, incompatible non-string types, public fields not copied (see *Decided*). |
| `FastMemberExtensionMethods` | `CanRead` / `CanWrite` on get-only and set-only properties and on fields (FastMember throws, the helpers return `false`). `GetMemberList`: the three overloads, order by `[Ordinal]` (members without it first), case-insensitive exclusion. `GetMemberValues`: explicit `propertyList`, `null` values. `SetMemberValue`: unknown property throws `ArgumentOutOfRangeException`, explicit accessor. Runtime type for both (see *Decided*). |
| `PropertiesComparer` | Different values return `false`, different property types return `false`, `null` on one side, both `null`, `orderedProperties` restricts the comparison (a difference outside the list is ignored), `useUnderlyingTypeForNullables` true and false (bug 3), properties missing on one side (see *Decided*). |
| `TypeExtensionMethods` | `GetDefaultValue` (value type, reference type, nullable, struct). `IsSimpleType` for `string`, `DateTime`, `decimal`, an enum, nullable primitives, and `Guid` / `TimeSpan` (not simple). `IsNullableType(null)`. `IsNumericType` (see *Decided*). `IsTupleType` / `IsValueTupleType` for 1, 7 and 8+ elements (nested rest). `IsDictionaryType` (see *Decided*). `IsDerivedType` for the same type and an interface. `IsConcreteType` for an interface, a delegate, a struct. |
| `ObjectActivator` | A type without a public parameterless constructor throws `NotSupportedException` with the type name (IL and expression variants). Every call of a delegate returns a new instance. `CreateConstructorDelegate`: reference and value-type arguments, struct result boxed. `CreateInstance` with arguments, including `null` for a nullable parameter (bug 7). Constructor choice (see *Decided*). |

## Weak tests to rewrite

- **Layout**: `ReflectionExtensionMethodsTests.cs` holds the tests of five classes. Split into `ReflectionExtensionMethodsTests`, `FastMemberExtensionMethodsTests`, `TypeExtensionMethodsTests`, `PropertiesComparerTests`, `ObjectActivatorTests`; move the fixture types to their own file. Remove the commented-out `DynamicCtor` test (replaced by the `CreateInstance` tests).
- **Fixtures**: `Entity` and `ConcreteEntity` override `Equals` with lax logic (a blank `Drug` matches anything), and `ConcreteEntity.Equals` checks `obj is not Entity`, so it is always `false`. Drop the overrides and assert with `BeEquivalentTo`.
- **`CreateInstance_AllActivationStrategies_ReturnNewInstancesOfType`**: a benchmark (4 million allocations, timing assertions) inside a unit test, non-deterministic. Performance is not a behaviour to pin here: drop the timing, keep "each call returns a new instance of the type".
- **`GetTypeHierarchy_ConcreteType_...`**: asserts only the count. Assert the exact types in order.
- **`GetMemberList_ExcludedMember_...`**: asserts only the count. Assert names and order.
- **`GetUnorderedPropertyList_ExcludedProperty_...`**: `Contain` passes even if the excluded property is still there. Use `BeEquivalentTo`.
- **`GetMemberValues_ExcludedProperty_...`**: the comment says "order matters" but keys and values are checked separately with `Contain`, so neither the exclusion nor the key-value pairing is pinned. Assert the dictionary with `BeEquivalentTo`, and the key order with `Equal` if the order is the behaviour.
- **`GetPropertyValues_ExcludedProperty_...`**: same, keys and values checked separately. Assert the pairs and the order.
- **`ToEntityList_FourRows_...`**: checks one row of four through the lax `Equals`, and uses `DateTime.Now`. Assert all rows with `BeEquivalentTo` and a fixed date.
- **`CompareProperties_SameValuesWithExclusion_ReturnsTrue`**: `orderedProperties` selects the properties to compare, it does not exclude; two behaviours in one test, positive cases only. Split and rename.
- **`HasAttribute_InheritedAndMissingAttributes_...`**: five behaviours over two overloads (`Type` and `PropertyInfo`). Split per behaviour.
- **Bundled `Is*` tests** (`IsSimpleType`, `GetNonNullableType`, `IsNullableType`, `IsNumericType`, `IsTupleType`, `IsValueTupleType`, `IsDictionaryType`, `IsDerivedType`, `IsConcreteType`): several asserts per method. Turn each into a `true` theory and a `false` theory with `InlineData` types.
- **`CreateInstanceIL_Type_...`, `CreateInstanceExpression_Type_...`**: generic and non-generic overloads in one test. Split.
- **`GetAttributeOfType_AttributedProperty_...`**: asserts `NotBeNull`. Assert the attribute instance type (and its data, using an attribute that carries some).
- Typo `expetedProps` in several tests.

## Refactors

- **`TypeExtensionMethods`**: the private helpers `IsTupleOfSimpleTypes`, `IsValueTupleOfSimpleTypes`, `IsTupleOfMixedTypes`, `IsValueTupleOfMixedTypes`, `IsTupleOrValueTupleOfComplexTypes` are never called. Remove them.
- **`CreateDynamicConstructor`**: the fix of bug 7 removes the `Nullable<T>` branch entirely.

## Open decisions

Behaviours that look wrong but need a product call. Do not pin them in a test and do not change them
until decided.

None left open.

### Decided

- **`CompareProperties` with properties missing on one side**: the comparison is symmetric. Without `orderedProperties`, all the properties of both types are compared: if the two sets of names differ, the result is `false` (today the properties only on `R` are ignored, and a property missing on `R` throws `ArgumentNullException`). With `orderedProperties`, every listed name must exist on both types, otherwise `ArgumentException` naming the property. Tests: extra property on `T`, extra property on `R` (both `false`, in both argument orders), listed name missing on either type (`ArgumentException`).
- **`CopyPropertyValues` between incompatible non-string types** (`int` → `long`): today FastMember casts the value and throws `InvalidCastException`. When the value is not assignable to the destination type, convert it with `ConvertTo`; a value that is already assignable (same type, `int` → `int?`, derived → base) is copied as-is, without conversion. A conversion that cannot be done still throws. Tests: `int` → `long` copies the value, derived → base copies the reference, a non-convertible pair throws.
- **`CopyPropertyValues` copies properties only**: public fields are not copied. Today they are skipped only because `CanRead`/`CanWrite` return `false` on fields; the method keeps relying on them, with no extra reflection (FastMember does not tell properties from fields). `CanRead()`/`CanWrite()` keep returning `false` when FastMember throws (fields included): `false` means "FastMember cannot handle this member". Tests: a public field is not copied; `CanRead`/`CanWrite` on a field return `false`.
- **`ToEntity` with a `DBNull` cell for a non-nullable value-type property** (a NULL column into an `int`): throw `InvalidCastException` naming the column and the property, instead of writing a silent default (`0`, `DateTime.MinValue`). A column that can be NULL maps to a nullable property (bug 2). Test: `DBNull` into `int` throws, the message names the column.
- **`IsNumericType`**: `char` (an integral type) and enums (through their underlying type) stay numeric. Nullables are unwrapped first: `int?` and `MyEnum?` are numeric (today `false`, because `Type.GetTypeCode(Nullable<T>)` is `Object`). Tests: every numeric type, `char`, an enum, their nullable versions (`true`); `bool`, `string`, `DateTime`, a class, `null` (`false`).
- **`IsDictionaryType`** recognises the generic dictionaries too: `true` for a type that implements `IDictionary`, `IDictionary<,>` or `IReadOnlyDictionary<,>`, and for those interfaces themselves. Today only the non-generic `IDictionary` counts, so `IDictionary<string, object>`, `IReadOnlyDictionary<,>` and `ExpandoObject` reach `EntityDataRecordMapper` in Hector.Data instead of its "dictionary not supported" error. Tests: `Dictionary<,>`, `Hashtable`, `IDictionary<,>`, `IReadOnlyDictionary<,>`, a read-only-only implementation, `ExpandoObject` (`true`); `List<>`, `string`, a class (`false`).
- **Exclusions are case-insensitive everywhere**: `GetPropertyInfoList` and `GetHierarchicalOrderedPropertyList` move to `OrdinalIgnoreCase`, like every other method of the library. Tests: `"date"` excludes `Date` in both.
- **`SetMemberValue` / `GetMemberValues` use the runtime type**: without an explicit `TypeAccessor`, the accessor is built from `item.GetType()` instead of `typeof(T)`, like `GetMemberList<T>(obj)`. An object typed as `object` or as a base class works and exposes all its properties. Tests: `object o = new X()` reads and writes `X`'s properties; an object typed as its base class returns the derived properties too.
- **Structs**: `SetMemberValue` gets `where T : class`. With a struct it receives a copy and boxes it again, so the value was silently lost; now it is a compile error (breaking only for code that never worked). `ToEntity` / `ToEntityList` support structs: they box the new instance once, set the values on the box and return it unboxed, instead of going through `SetMemberValue`. Test: `ToEntityList` into a struct returns the row values.
- **Constructor choice in `ObjectActivator`**: `CreateConstructorDelegate(Type)` and `CreateDynamicConstructor(Type)` (and so `CreateInstance(Type, object[])`) require a type with exactly one public constructor, otherwise `NotSupportedException` naming the type; today they take `GetConstructors().First()`, whose order is not guaranteed. New overloads `(Type type, Type[] parameterTypes)` pick the constructor by signature, and throw `NotSupportedException` when no constructor matches. Tests: single constructor, several constructors without signature (throws), with signature (picks the right one), signature with no match (throws).
- **`ExcelReader` (Hector.Excel) uses `CreateILConstructorDelegate`**: it calls `CreateConstructorDelegate(typeof(T))` with no arguments, so it relies on `First()` being the parameterless constructor. It moves to `CreateILConstructorDelegate`, which looks for the parameterless constructor explicitly and is the fastest strategy. Measured on 5 million instances, Release: `new` 33.5 ms, IL delegate 54.4 ms, expression delegate 66.9 ms, `CreateConstructorDelegate` with `[]` 67.0 ms, `Activator.CreateInstance` 86.3 ms. A change outside `Hector.Reflection`, tied to this decision.

## Breaking changes

To note in the release notes:

- `SetMemberValue` gets `where T : class`: callers with a struct no longer compile (that code never worked).
- `CreateConstructorDelegate(Type)`, `CreateDynamicConstructor(Type)` and `CreateInstance(Type, object[])` throw `NotSupportedException` on a type with several public constructors; use the overloads with a signature.
- `IsDictionaryType` returns `true` for generic dictionaries: in Hector.Data such types are now rejected with "A dictionary type is not supported" instead of being mapped as entities.
- `IsNumericType` returns `true` for nullable numerics and nullable enums.
- `CompareProperties` returns `false` (instead of ignoring them) when `R` has properties that `T` lacks, and throws `ArgumentException` for a name in `orderedProperties` missing on either type.
- `GetPropertyInfoList` and `GetHierarchicalOrderedPropertyList` exclude case-insensitively.
- `ToEntity` throws `InvalidCastException` for `DBNull` into a non-nullable value type (today `ArgumentNullException`).

## Acceptance criteria

- Every behaviour in *Missing coverage* has a test; every test in *Weak tests to rewrite* is rewritten or split.
- The seven bugs are fixed, each with a test that fails on the old code.
- Every item in *Decided* is implemented and pinned by the tests it lists.
- No timing assertion, no `DateTime.Now` in expected values.
- `dotnet test src/Hector.Reflection.Tests` is green, and so are the unit suites of the libraries that depend on it (`--filter-not-trait "Category=Integration"` on `Hector.Excel.Tests` and the `Hector.Data.*.Tests`), since `ExcelReader`, `IsDictionaryType` and the exclusion and constructor rules change behaviour they use.
- Test classes follow the layout and naming rules of `docs/architecture/testing.md`.

# 03. Hector.Json

Tests: `src/Hector.Json.Tests`.

## Verdict

The library is almost untested. `ExpandoObjectConverterTests` is the only test class, with two weak tests.
`NumberToStringConverter`, `StringToInt16/32/64Converter` and `JsonExtensionMethods` have no tests. The
review found **six bugs**, none exposed by the existing tests. The behaviours below were confirmed by
running them.

## Bugs to fix

Each one is fixed together with the tests that expose it.

| # | Where | Behaviour today | Expected |
|---|---|---|---|
| 1 | `ExpandoObjectConverter.Read`, string token | Tries base64 before `Guid` and plain string: every string that is valid base64 becomes a `byte[]` (`"abcd"`, `"true"`, `"name"`, a GUID without dashes) | A string is a date (see *Decisions*) or a `Guid` when it parses as one, otherwise a `string`. No base64 detection. |
| 2 | `ExpandoObjectConverter.ReadArray` with elements of different types or a `null` element | Types the array by its first element: `[1,"a"]` and `[1,3000000000]` (`int` and `long`) throw `InvalidCastException`, `[null,1]` throws `NullReferenceException` | `JsonException` with a clear message (see *Decisions*). |
| 3 | `NumberToStringConverter.Read` with a non-integer or out-of-`long` number (`12.5`, `99999999999999999999`) | Calls `reader.GetString()` on a number token, which throws `InvalidOperationException` (surfaced by the serializer as `JsonException`) | Returns the number as written in the JSON (`"12.5"`), read from the raw token. |
| 4 | `StringToNumberConverter<T>.Read` with a non-integer number token (`1.5`) | Same `GetString()` call on a number token, `InvalidOperationException` | Converts the raw number text, so the outcome is the same as for the string `"1.5"` (a `JsonException`, bug 6). |
| 5 | `ExpandoObjectConverter.ReadObject` with a duplicate key (`{"a":1,"a":2}`) | `ArgumentException` from the dictionary | Follows `JsonSerializerOptions.AllowDuplicateProperties`: last value wins by default, `JsonException` when `false` (see *Decisions*). |
| 6 | `NumberToStringConverter.Read`, `StringToNumberConverter<T>.Read` failures | `FormatException` (`"abc"`) and `OverflowException` (`40000` into `Int16`) escape raw, without the JSON path; unsupported tokens (`true`, and `null` for the integer converters) throw `NotSupportedException` | Every read failure throws `JsonException`, with the original exception as `InnerException` when there is one (see *Decisions*). |

The `TryGetInt16` branch in both number converters is dead code (`TryGetInt32` already accepts every
`Int16` value): remove it with fixes 3 and 4.

## Missing coverage

Behaviours to pin. "Failure paths" means invalid and null input, empty input, and conflicting data.

| Area | Behaviours to cover |
|---|---|
| `ExpandoObjectConverter.Read`, scalars | `null`, `true`, `false`, plain string, empty string, ISO date string with `Z` or without an offset to `DateTime` (with its value and `Kind`), with a numeric offset to `DateTimeOffset` (with its value and offset, kept on round trip), GUID string to `Guid` (with its value), a base64-looking string stays a `string` (bug 1). |
| `ExpandoObjectConverter.Read`, numbers | `int` within `Int32` range, `long` beyond it. `FloatFormat.Double` gives `double`; `FloatFormat.Decimal` gives `decimal` with the exact value. A number beyond `decimal` range (`1e30`) with `FloatFormat.Decimal`: `JsonException` with `UnknownNumberFormat.Error`, `JsonElement` holding the raw number with `UnknownNumberFormat.JsonElement`. A number beyond `double` range (`1e400`) with `FloatFormat.Double` gives `double.PositiveInfinity`. |
| `ExpandoObjectConverter.Read`, arrays | Non-empty array with no `null` and every element of the same type is typed by it (`[1,2]` is `int[]`, an array of objects is `ExpandoObject[]`). Empty array is `object[]`. Mixed types (`[1,"a"]`, `[1,3000000000]`) and a `null` element (first or later): `JsonException` (bug 2). |
| `ExpandoObjectConverter.Read`, objects | `ObjectFormat.Expando` gives `ExpandoObject`, `ObjectFormat.Dictionary` gives `Dictionary<string, object>`. Empty object. Nested objects and arrays keep the format at every level. Duplicate key: last value wins with default options, `JsonException` with `AllowDuplicateProperties = false`, for both `ObjectFormat` values (bug 5). |
| `ExpandoObjectConverter.Write` | A plain `new object()` writes `{}`. Any other value is written by its runtime type. The converter only runs for values declared as `object` (e.g. an `object` property): test it that way, not by serializing an `ExpandoObject` declared as such. |
| `ExpandoObjectConverter` | Parameterless constructor defaults: `FloatFormat.Double`, `UnknownNumberFormat.Error`, `ObjectFormat.Expando`. |
| `NumberToStringConverter` | Number token within `Int32` and `Int64` range, negative numbers, non-integer and out-of-range numbers (bug 3). String token passes through unchanged. JSON `null` gives `null`. A token that is neither (`true`, an object): `JsonException` (bug 6). `Write` writes a quoted string. |
| `StringToInt16/32/64Converter` | Number token and numeric string token for each type. Value out of the target range (`40000` into `Int16`): `JsonException` with an `OverflowException` inner. Non-numeric string and empty string: `JsonException` with a `FormatException` inner. Non-integer number (bug 4). JSON `null` or `true`: `JsonException` (bug 6). `Write` writes an unquoted number, negative included. |
| `JsonExtensionMethods.ToJson` | `null` gives `""` (not `"null"`, see *Decisions*), and `null.ToJson().FromJson<T>()` gives `default`. Property names keep their casing (no camelCase). `indent: true` gives indented output, `false` a single line. |
| `JsonExtensionMethods.FromJson` | `null`, empty and whitespace-only input give `default`. Property names match case-insensitively. Numbers written as strings are accepted (web defaults). Invalid JSON: `JsonException`. |
| `JsonExtensionMethods.GetRawValue` | Number gives `double`, string gives `string`, booleans give `bool`, `null` and an undefined element (`default(JsonElement)`) give `null`, object and array throw `InvalidCastException`. A large integer loses precision (`9007199254740993` gives `9007199254740992`): pinned as a documented limit (see *Decisions*). |

## Weak tests to rewrite

- **`Write_ExpandoObject_ReturnsNonEmptyJson`**: serializes an `ExpandoObject` declared as `ExpandoObject`, so the converter (a `JsonConverter<object>`) is never called and the test checks the default serializer. It also only asserts `NotBeNullOrEmpty`. Replace it with the `Write` behaviours above.
- **`Read_JsonWithMixedValues_ReturnsTypedValues`**: one test with more than ten behaviours; asserts `(x is T).Should().BeTrue()`, which gives no useful failure message; never checks a value; never checks `byteArray` or the content of `customObject`. Split it into one test per token type (a `[Theory]` where the cases share a shape), asserting the type with `BeOfType<T>()` and the value.

## Test conventions

- A converter test can call `Read` on a `Utf8JsonReader` directly. A `ref struct` cannot be captured in a
  lambda, so failure paths go through a small helper that builds the reader and calls `Read`, not a
  hand-written `try/catch` in every test.

## Decisions

- **Array type** (`ExpandoObjectConverter`): an array is typed by its elements when it is non-empty, has no `null` and every element has the same type; an empty array is `object[]`. Mixed types and `null` elements are not supported: `Read` throws `JsonException("JSON arrays with mixed element types are not supported.")`. No numeric promotion (`int` + `long` is mixed, not `long[]`): one rule, no extra case to explain.
- **Date strings** (`ExpandoObjectConverter`): a string with a numeric offset (`+05:00`, `+00:00` included) is a `DateTimeOffset` with the offset as written; with `Z` or without an offset it is a `DateTime` (`Kind` `Utc` or `Unspecified`). The result never depends on the machine's time zone. An array holding both kinds is mixed (see *Array type*).
- **Duplicate keys** (`ExpandoObjectConverter`): follow `JsonSerializerOptions.AllowDuplicateProperties`, as the serializer does for typed objects, dictionaries and `JsonObject`: last value wins by default (`true`), `JsonException` when `false`.
- **Number converter failures** (`NumberToStringConverter`, `StringToInt16/32/64Converter`): every failure in `Read` (unsupported token, invalid format, overflow) throws `JsonException`, wrapping the original exception as `InnerException` when there is one. The serializer then adds the path, line and position, and callers catch one exception type, as for any other `System.Text.Json` error.
- **`GetRawValue` numbers**: stay `double`, so callers that cast to `double` keep working; the loss of precision only affects integers above 2^53. Document it in the method's XML doc comment and pin it with a test.
- **`ToJson(null)`** returns `""`, not `"null"`, for compatibility with callers that check for an empty string. It pairs with `FromJson` returning `default` for blank input. Document it in the method's XML doc comment and pin it with a test.

## Acceptance criteria

- Every behaviour in *Missing coverage* has a test; every test in *Weak tests to rewrite* is rewritten or split.
- Bugs 1 to 6 are fixed, each in the same commit as the tests that expose it.
- `dotnet test src/Hector.Json.Tests` is green.

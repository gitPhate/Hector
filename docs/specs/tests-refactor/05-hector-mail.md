# 05. Hector.Mail

Tests: `src/Hector.Mail.Tests` (does not exist yet).

## Verdict

The library has no tests and no test project. `MailModel` (message composition) and the
`MailKitMailClient` constructor (options validation) are pure and unit-testable; sending goes through a
MailKit `SmtpClient` created internally and is covered by integration tests against a real SMTP sink.
The review found **one bug** (attachments after a send) and six behaviours to change (options
registration, validation, footer separator, recipients, connection security, interface nullability).
Two of the changes are breaking (see *Breaking changes*).

## Changes to make

Each one is made together with the tests that pin it.

| # | Where | Behaviour today | Expected |
|---|---|---|---|
| 1 | `MailModel.ToMailMessage`, through `SendMailAsync(MailModel)` | The model's `Attachment` instances move into the `MailMessage`, which is disposed after the send and closes their streams: a second send (retry) or a second `ToMailMessage` fails with an `ObjectDisposedException` from inside MimeKit | A model **with attachments** is single-use: after a `ToMailMessage` that transferred attachments, the next call throws `InvalidOperationException` with a clear message (e.g. `"The mail model has already been sent; create a new one."`). A model **without attachments** stays reusable. |
| 2 | `DIExtensions.AddMailClient` | Registers `IMailClient` only; `SMTPOptions` must be registered by the caller, otherwise resolving fails | `AddMailClient(this IServiceCollection services, SMTPOptions? options = null)`, same pattern as `Hector.Data.*`: given options are registered as they are, otherwise `AddSingletonOption<SMTPOptions>()` (section `SMTPOptions`). `Hector.Mail` references `Hector.DependencyInjection`. |
| 3 | `MailKitMailClient` constructor | `options` null: `NullReferenceException`. `Host`, `Username`, `Password` null or blank: `ArgumentNullException` with the property name as `ParamName` | `options` null: `ArgumentNullException` (`ParamName = "options"`). `Host`, `Username`, `Password` null or blank: `ArgumentException("SMTP <field> is missing or blank.", "options")`. |
| 4 | `MailModel.ToMailMessage`, body | Always `Body + Environment.NewLine + Footer`, so a missing footer leaves a trailing new line, and in HTML the new line does not render | The separator is added only when the footer is not null or empty. Separator: `Environment.NewLine` for plain text, `"<br />"` when `ContainsHtml`. |
| 5 | `MailModel` constructors, `toAddressList` | Null: `ArgumentNullException` (`ParamName "values"`) from `string.Join`; empty: `ArgumentException` from `MailAddressCollection.Add("")`. Both only at `ToMailMessage`, i.e. at send time | Validated in the constructor (the one without sender delegates to the other): null → `ArgumentNullException("toAddressList")`; empty → `ArgumentException("At least one recipient is required.", "toAddressList")`. CC and BCC stay optional. |
| 6 | `SMTPOptions.EnableSSL`, `MailKitMailClient` connection | `EnableSSL = true` → `SecureSocketOptions.SslOnConnect`; `false` → `SecureSocketOptions.None`: no TLS at all, credentials sent in clear | New `public enum SmtpSecurity { None, Auto, SslOnConnect, StartTls, StartTlsWhenAvailable }`, mapped one to one onto the `SecureSocketOptions` member of the same name. `SMTPOptions.Security` replaces `EnableSSL` (removed), default `SslOnConnect`. |
| 7 | `IMailClient.SendMailAsync(bool, string, string, string?, string sender, ...)` | `string sender`, while the implementation takes `string?` and falls back to the configured sender | `string? sender` in the interface. |

## Missing coverage

Behaviours to pin.

### Unit

| Area | Behaviours to cover |
|---|---|
| `MailModel` | `Body` and `Footer` return the initial values and reflect later appends to `BodyBuilder`/`FooterBuilder`. Null footer: `Footer` is empty. `toAddressList` null or empty: exception (change 5). |
| `MailModel.ToMailMessage` | `From` is the model's `Sender` when set, the `sender` argument otherwise. Subject and `IsBodyHtml`. Body: without footer, exactly `Body`; with footer, plain text `Body + Environment.NewLine + Footer` and HTML `Body + "<br />" + Footer` (change 4). Several To addresses. CC and BCC null or empty: no recipients; set: all of them. A quoted display name with a comma (`"Rossi, Mario" <m@x.it>`) stays one recipient with the right name and address (`ToMailMessage_QuotedDisplayNameWithComma_KeepsSingleRecipient`). Attachments from both `AddAttachment` overloads are present with name and content. Second call with attachments: `InvalidOperationException`; second call without attachments: succeeds (change 1). |
| `MailModel.Dispose` | Closes the attachment streams, including the one passed to `AddAttachment(string, Stream)` (`CanRead == false`). |
| `MailKitMailClient` constructor | `options` null; `Host`, `Username`, `Password` each null and blank: type, `ParamName` and message (change 3). |
| `SMTPOptions` | Created without `Security` (parameterless constructor, as used by the configuration binder): `Security == SslOnConnect`. |
| `AddMailClient` | Options passed: `IMailClient` resolves to a `MailKitMailClient` built from them. No options, `SMTPOptions` section in configuration: resolves. No options, no section: resolving throws `InvalidOperationException` (change 2). Resolved twice: same instance. |

### Integration

`IntegrationTests/MailKitMailClientIntegrationTests`, `[Trait("Category", "Integration")]`, against the
sink described in *Test project*. Every send uses `Security = None`, the sink being in clear.

| Area | Behaviours to cover |
|---|---|
| Sender precedence | `MailModel.Sender` > `sender` argument > `SMTPOptions.Sender` > `SMTPOptions.Username` (Sender blank). |
| Message content | To, CC and BCC recipients, subject, body (plain and HTML), attachments with name and content, as received by the sink. Short overloads send plain text without footer. |
| Connection security | `[Theory]` on `SslOnConnect` and `StartTls` against the sink in clear: the send fails. This proves the option is honoured and that there is no silent fallback to clear text. |

### Not tested

- **Address format** (`["a@x.it", ""]`, `["not-an-address"]`): left to .NET (`FormatException` from
  `ToMailMessage`); a test would pin .NET, not Hector.
- **`Port`**: not validated by Hector. MailKit treats `0` as the default port for the chosen security mode
  and rejects values outside 0-65535 at connect time.
- **`Auto` and `StartTlsWhenAvailable`**, and a successful `SslOnConnect`/`StartTls` send: they need a
  TLS-enabled sink and a test certificate, out of proportion for a one-to-one mapping.
- **Interface nullability** (change 7): no behaviour of its own; the sender fallback is covered by the
  integration tests.

## Test project

- `src/Hector.Mail.Tests`, importing `Hector.Tests.props`, referencing only `Hector.Mail`, added to
  `Hector.slnx` under `/Tests/`.
- Unit tests use a real `ServiceCollection` and in-memory configuration for `AddMailClient`, as in
  `Hector.DependencyInjection.Tests`.
- The SMTP sink is **Mailpit** (`axllent/mailpit`) started with **Testcontainers** by an xUnit fixture
  shared by the integration class. Assertions read the received message through the Mailpit HTTP API.
  Docker must be running; without it the integration tests fail (no skip, per `testing.md`).
  `Testcontainers` goes in `Directory.Packages.props`, referenced by the test project only. This is the
  first integration test in the repo that needs external infrastructure.

## Decisions

- **Address joining is not a bug.** `MailAddressCollection.Add` parses a comma-separated list honouring
  quotes (verified on .NET 10.0.16): a quoted display name with a comma stays one address. An unquoted one
  is an invalid address anyway (`FormatException`). Pinned by a test, no source change.
- **Single-use model, attachments only.** Copying the attachment content to make the model reusable was
  rejected, and so was rewinding the caller's stream (it needs a seekable stream and stopping
  `MailMessage` from disposing the attachments). The guard applies only when attachments were transferred,
  so a model without attachments behaves as today.
- **The model owns the attachment stream.** `AddAttachment(string, Stream)` takes ownership: the stream is
  closed after the send, or by `MailModel.Dispose` if never sent; the caller must not use or dispose it.
  Documented in the method's XML comment. A `leaveOpen` parameter is a possible future, compatible
  extension (`bool leaveOpen = false`); not added without a real caller, since honouring it needs a
  non-closing stream wrapper.
- **Options validation.** Missing fields are an invalid constructor argument, hence `ArgumentException`
  with `ParamName = "options"`. `InvalidOperationException` stays the type for a missing configuration
  section, thrown by `AddSingletonOption` before the constructor runs.
- **Footer separator.** `Environment.NewLine` is kept for plain text: SMTP and MimeKit normalise line
  endings to CRLF on the wire, so the received mail is the same on every OS, and the test builds the
  expected body with `Environment.NewLine`. Known limit: with a full HTML document as body
  (`<html>…</html>`) the footer lands after `</html>`; composing a full document is the caller's job.
- **Connection security.** The library exposes its own enum so callers do not depend on MailKit and choose
  the mode themselves; in configuration it binds from a string (`"Security": "StartTls"`).
  - Default `SslOnConnect`: implicit TLS, no clear-text phase, preferred by RFC 8314.
  - `StartTls` is strict (fails when the server does not offer STARTTLS). `StartTlsWhenAvailable` and
    `Auto` (on ports other than 465) are exposed for completeness but are open to a downgrade attack.
    `None` sends credentials in clear.
  - Servers that offer only STARTTLS on port 587 (e.g. Microsoft 365) need `"Security": "StartTls"`.
- **`AddMailClient`** follows the `Hector.Data.*` pattern for consistency across libraries.

## Breaking changes

- `SMTPOptions.EnableSSL` is removed and the positional record gains `Security`. Configuration must replace
  `"EnableSSL": true` with `"Security": "SslOnConnect"` (or omit it, the default) and
  `"EnableSSL": false` with an explicit mode. A configuration without either key moves from no TLS to
  `SslOnConnect`.
- `AddMailClient()` now registers `SMTPOptions` from configuration, overriding an `SMTPOptions`
  registration made earlier by the caller. Callers registering their own options pass them to
  `AddMailClient(options)`. No caller in the repo.
- `MailModel` and `MailKitMailClient` throw earlier and with different exception types (changes 3 and 5),
  and a model with attachments cannot be sent twice (change 1).

## Acceptance criteria

- The test project exists as described in *Test project*.
- Every behaviour in *Missing coverage* has a test.
- Changes 1 to 7 are made, each in the same commit as the tests that pin it.
- `dotnet test src/Hector.Mail.Tests --filter-not-trait "Category=Integration"` is green, and so is
  `--filter-trait "Category=Integration"` with Docker running.

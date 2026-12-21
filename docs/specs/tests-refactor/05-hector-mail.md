# 05. Hector.Mail

Tests: `src/Hector.Mail.Tests` (does not exist yet).

## Verdict

The library has no tests and no test project. `MailModel` (message composition), options validation and
the convenience overloads are pure and unit-testable; sending goes through a MailKit `SmtpClient` created
internally and is covered by integration tests against a real SMTP sink. The review found **one bug**
(attachments after a send) and behaviours to change in options registration and validation, footer
separator, recipients, connection security, the shape of `IMailClient` and cancellation. Several changes
are breaking (see *Breaking changes*).

## Changes to make

Each one is made together with the tests that pin it.

| # | Where | Behaviour today | Expected |
|---|---|---|---|
| 1 | `MailModel.ToMailMessage`, through `SendMailAsync(MailModel)` | The model's `Attachment` instances move into the `MailMessage`, which is disposed after the send and closes their streams: a second send (retry) or a second `ToMailMessage` fails with an `ObjectDisposedException` from inside MimeKit | A model **with attachments** is single-use: after a `ToMailMessage` that transferred attachments, the next call throws `InvalidOperationException` with a clear message (e.g. `"The mail model has already been sent; create a new one."`). A model **without attachments** stays reusable. |
| 2 | `DIExtensions.AddMailClient` | Registers `IMailClient` only; `SMTPOptions` must be registered by the caller, otherwise resolving fails | `AddMailClient(this IServiceCollection services, SMTPOptions? options = null)`, same pattern as `Hector.Data.*`: given options are registered as they are, otherwise `AddSingletonOption<SMTPOptions>()` (section `SMTPOptions`). `Hector.Mail` references `Hector.DependencyInjection`. |
| 3 | Options validation, today private in the `MailKitMailClient` constructor | `options` null: `NullReferenceException`. `Host`, `Username`, `Password` null or blank: `ArgumentNullException` with the property name as `ParamName` | Public `SMTPOptions.Validate()`, returning the normalised options (blank `Sender` replaced by `Username`): `Host`, `Username`, `Password` null or blank → `ArgumentException("SMTP <field> is missing or blank.", "options")`. The `MailKitMailClient` constructor throws `ArgumentNullException` (`ParamName = "options"`) for null options, then calls `Validate()`. |
| 4 | `MailModel.ToMailMessage`, body | Always `Body + Environment.NewLine + Footer`, so a missing footer leaves a trailing new line, and in HTML the new line does not render | The separator is added only when the footer is not null or empty. Separator: `Environment.NewLine` for plain text, `"<br />"` when `ContainsHtml`. |
| 5 | `MailModel` constructors, `toAddressList` | Null: `ArgumentNullException` (`ParamName "values"`) from `string.Join`; empty: `ArgumentException` from `MailAddressCollection.Add("")`. Both only at `ToMailMessage`, i.e. at send time | Validated in the constructor (the one without sender delegates to the other): null → `ArgumentNullException("toAddressList")`; empty → `ArgumentException("At least one recipient is required.", "toAddressList")`. CC and BCC stay optional. |
| 6 | `SMTPOptions.EnableSSL`, `MailKitMailClient` connection | `EnableSSL = true` → `SecureSocketOptions.SslOnConnect`; `false` → `SecureSocketOptions.None`: no TLS at all, credentials sent in clear | New `public enum SmtpSecurity { None, Auto, SslOnConnect, StartTls, StartTlsWhenAvailable }`, mapped one to one onto the `SecureSocketOptions` member of the same name. `SMTPOptions.Security` replaces `EnableSSL` (removed), default `SslOnConnect`. |
| 7 | `IMailClient` and its convenience overloads | Four `SendMailAsync` overloads in the interface, all implemented by `MailKitMailClient`; the 8-parameter one declares `string sender` while the implementation takes `string?` | `IMailClient` has one method, `SendMailAsync(MailModel, CancellationToken)`. The convenience overloads become extension methods on `IMailClient` (`MailClientExtensions`) that build a `MailModel` and call it; `sender` is `string?` (null: the model has no `Sender`, so the client's configured sender applies). |
| 8 | `IMailClient.SendMailAsync(MailModel)` and the convenience overloads | No cancellation | Last parameter `CancellationToken cancellationToken = default`; `MailKitMailClient` passes it to `ConnectAsync`, `AuthenticateAsync`, `SendAsync` and `DisconnectAsync`. |
| 9 | Convenience overloads | Optional `ccAddressList` and `bccAddressList` parameters | Removed: a convenience overload sends a plain mail to one list of recipients. CC, BCC, attachments and footer go through `SendMailAsync(MailModel)`. |
| 10 | `SMTPOptions`, `MailKitMailClient` authentication | Always authenticates; Username and Password always required | New `SMTPOptions.Authenticate`, default `true` (last positional parameter, also set by the parameterless constructor). `false`: `AuthenticateAsync` is not called; `Validate()` no longer requires Username and Password but requires `Sender` (`ArgumentException("SMTP sender is missing or blank.", "options")`), since there is no Username to fall back on. |
| 11 | `MailKitMailClient.SendMailAsync` / `NewSmtpClient` | `NewSmtpClient` creates, connects and authenticates the client and returns it; when `ConnectAsync` or `AuthenticateAsync` throws, the client is never disposed and the socket stays open (`CLOSE_WAIT` on the server) | `SendMailAsync` creates the client with a single `using`, then calls a helper (`ConnectAndAuthenticateAsync(client, cancellationToken)`) that takes the client and does not return it, then sends and disconnects. Every path, success or failure, disposes the client. |

## Missing coverage

Behaviours to pin.

### Unit

| Area | Behaviours to cover |
|---|---|
| `MailModel` | `Body` and `Footer` return the initial values and reflect later appends to `BodyBuilder`/`FooterBuilder`. Null footer: `Footer` is empty. `toAddressList` null or empty: exception (change 5). |
| `MailModel.ToMailMessage` | `From` is the model's `Sender` when set, the `sender` argument otherwise. Subject and `IsBodyHtml`. Body: without footer, exactly `Body`; with footer, plain text `Body + Environment.NewLine + Footer` and HTML `Body + "<br />" + Footer` (change 4). Several To addresses. CC and BCC null or empty: no recipients; set: all of them. A quoted display name with a comma (`"Rossi, Mario" <m@x.it>`) stays one recipient with the right name and address (`ToMailMessage_QuotedDisplayNameWithComma_KeepsSingleRecipient`). Attachments from both `AddAttachment` overloads are present with name and content. Second call with attachments: `InvalidOperationException`; second call without attachments: succeeds (change 1). |
| `MailModel.Dispose` | Closes the attachment streams, including the one passed to `AddAttachment(string, Stream)` (`CanRead == false`). |
| `SMTPOptions.Validate` | `Host`, `Username`, `Password` each null and blank: type, `ParamName` and message. `Sender` blank: the returned options have `Sender == Username`; set: kept (change 3). `Authenticate = false`: blank Username and Password accepted; blank `Sender` rejected (change 10). |
| `SMTPOptions` | Created without `Security` and `Authenticate` (parameterless constructor, as used by the configuration binder): `Security == SslOnConnect`, `Authenticate == true`. |
| `MailKitMailClient` constructor | `options` null: `ArgumentNullException`. Invalid options (one case): rejected with the `Validate()` exception. |
| `MailClientExtensions` | Each convenience overload calls `SendMailAsync(MailModel, CancellationToken)` on a substituted `IMailClient` (NSubstitute; the call is the behaviour) with a model holding the given subject, body, footer, sender and To recipients, no CC/BCC, `ContainsHtml` as passed (false for the short overloads), and the same token. Null `sender`: the model's `Sender` is null (changes 7, 8, 9). |
| `AddMailClient` | Options passed: `IMailClient` resolves to a `MailKitMailClient` built from them. No options, `SMTPOptions` section in configuration: resolves. No options, no section: resolving throws `ArgumentNullException` (`ParamName = "SMTPOptions"`), as `GetRequiredOption` does (change 2). Resolved twice: same instance. |

### Integration

`IntegrationTests/MailKitMailClientIntegrationTests`, `[Trait("Category", "Integration")]`, against the
sinks described in *Test project*. Every send uses `Security = None`, the sinks being in clear, and the
**auth sink** with `Authenticate = true` unless stated otherwise.

| Area | Behaviours to cover |
|---|---|
| Sender | `MailModel.Sender` when set; otherwise `SMTPOptions.Sender`; otherwise (Sender blank) `SMTPOptions.Username`. |
| Message content | A `MailModel` sent with `SendMailAsync(MailModel)`: To, CC and BCC recipients, subject, body (plain and HTML), attachments with name and content, as received by the sink. |
| Connection security | `[Theory]` on `SslOnConnect` and `StartTls` against the sink in clear: the send fails. This proves the option is honoured and that there is no silent fallback to clear text. |
| Authentication | Against the **no-auth sink**: `Authenticate = false` → the mail is received; `Authenticate = true` → the send fails, the server offering no AUTH. This proves the flag is honoured (change 10). |
| Cancellation | An already cancelled token: `OperationCanceledException` (`ThrowAsync<OperationCanceledException>()`, which also accepts `TaskCanceledException`) and the sink receives no mail (change 8). |

### Not tested

- **Address format** (`["a@x.it", ""]`, `["not-an-address"]`): left to .NET (`FormatException` from
  `ToMailMessage`); a test would pin .NET, not Hector.
- **`Port`**: not validated by Hector. MailKit treats `0` as the default port for the chosen security mode
  and rejects values outside 0-65535 at connect time.
- **`Auto` and `StartTlsWhenAvailable`**, and a successful `SslOnConnect`/`StartTls` send: they need a
  TLS-enabled sink and a test certificate, out of proportion for a one-to-one mapping.
- **Disposing the client on a connect or authentication failure** (change 11): a leaked socket is not
  observable through the result of the send. The failure paths themselves are covered by the negative
  integration tests (security, authentication), which assert the exception.
- **Convenience overloads end to end**: they only build a `MailModel`, covered by the unit tests on
  `MailClientExtensions`; sending a model is covered by the integration tests.

## Test project

- `src/Hector.Mail.Tests`, importing `Hector.Tests.props`, referencing only `Hector.Mail`, added to
  `Hector.slnx` under `/Tests/`.
- Unit tests use a real `ServiceCollection` and in-memory configuration for `AddMailClient`, as in
  `Hector.DependencyInjection.Tests`.
- The SMTP sink is **Mailpit** (`axllent/mailpit`) started with **Testcontainers** by an xUnit fixture
  shared by the integration class, in two configurations:
  - **auth sink**: `MP_SMTP_AUTH_ACCEPT_ANY=true` and `MP_SMTP_AUTH_ALLOW_INSECURE=true`, so it offers AUTH
    in clear and accepts any credentials;
  - **no-auth sink**: Mailpit defaults, AUTH not offered (MailKit's `AuthenticateAsync` fails against it).

  A single "accept any" sink could not prove that authentication is skipped, since it accepts sends with
  or without credentials. Assertions read the received message through the Mailpit HTTP API.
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
  with `ParamName = "options"`. A missing configuration section stays an
  `ArgumentNullException` (`ParamName` is the section name), thrown by `AddSingletonOption` before the
  constructor runs. Validation lives on `SMTPOptions`
  so that any SMTP-based `IMailClient` implementation reuses it.
- **One-method interface, overloads as extension methods.** A new `IMailClient` implementation, for
  another mail library or transport, writes only `SendMailAsync(MailModel, CancellationToken)` and gets
  every convenience overload, without inheriting from anything. An abstract base class was rejected: it
  would force every implementation to take and validate `SMTPOptions` (meaningless for a non-SMTP
  transport such as an HTTP API) and would not help decorators (retry, logging) or test fakes. Mocks also
  get simpler: one method to substitute and verify. The only loss is that an implementation cannot
  override a convenience overload; no case needs it.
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
- **Sending without authentication** (relays and internal servers without AUTH) is an explicit flag,
  `Authenticate`, named in the positive to avoid a double negative (`"Authenticate": false`). Inferring
  it from a blank Username was rejected: a forgotten setting would silently become an anonymous send.
- **Client lifetime.** One `using` at creation instead of a factory method that returns the client and
  disposes it in a `catch`: the factory has to hand ownership to the caller on success and dispose on
  failure, two paths where a misplaced `using` disposes the client it returns. With the single `using`
  there is one disposal point and no method returns a client.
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
- `IMailClient` keeps only `SendMailAsync(MailModel, CancellationToken)` (changes 7, 8): calls to the
  convenience overloads stay source compatible (extension methods in the `Hector.Mail` namespace), but
  other implementations of the interface and mocks set up on the removed members break, and so does
  binary compatibility.
- The convenience overloads lose `ccAddressList` and `bccAddressList` (change 9): callers sending CC or
  BCC build a `MailModel`.

## Acceptance criteria

- The test project exists as described in *Test project*.
- Every behaviour in *Missing coverage* has a test.
- Changes 1 to 11 are made, each in the same commit as the tests that pin it (change 11 has none, see
  *Not tested*).
- `dotnet test src/Hector.Mail.Tests --filter-not-trait "Category=Integration"` is green, and so is
  `--filter-trait "Category=Integration"` with Docker running.

# Stage 29: Email For Forgotten Passwords — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A site given a way to send mail (the owner's mail service, or any mail server, chosen by a setting) sends the forgotten-password message to the right address with a link at the user's own address; a site given none says so and does not offer the link; the host administrator can see the state of mail and send a test.

**Architecture:** Mail settings are read from configuration into one record and checked with the other production settings. `IMailProvider` sends one message; two providers implement it, `SendGridMail` (the owner's mail service, over its web API with plain HTTPS) and `SmtpMail` (any mail server, MailKit), and `Email:Provider` picks one. One sender implements the framework's `IEmailSender` over the picked provider, sending nothing when none is set. The framework's account emailer and forgot-password page model are replaced by WellStrap's, which compose the message, build the link from the tenant's address, and answer the same whatever happened. A host-only application service backs a new Email page in the web app.

**Tech Stack:** .NET 11, ABP 11.0.1 (Emailing, Account), `HttpClient`, MailKit, Razor pages, React 19 + TanStack Query, xUnit + Shouldly, Vitest + msw.

**Spec:** `docs/superpowers/specs/2026-12-18-wellstrap-stage-29-email-design.md`. Mockups: `docs/mockups/stage-29/`.

## Global Constraints

- No password, reset link or message body in any log outside development. In development the whole message may be logged.
- The Email page and its API never return a key or a password. No fault's text holds one.
- Only `SendGridMail`, `SmtpMail`, the place that picks a provider, and the guides name a provider. The mail service is called over plain HTTPS; its library is not added.
- Click and open tracking are turned off in every request to the mail service.
- The test message goes only to the caller's own address.
- The forgot-password answer is the same for an unknown address, a known one, and a failed send.
- No real company, agency, form, state or equipment maker named in code, copy or docs. Example addresses use `example.com` / `.example`.
- Nothing from the research data.
- Settings names exactly as the spec's section 5: `Email:Provider`, `Email:FromAddress`, `Email:FromName`, `Email:SendGrid:ApiKey`, `Email:SendGrid:Endpoint`, `Email:Smtp:Host`, `Email:Smtp:Port`, `Email:Smtp:Security`, `Email:Smtp:UserName`, `Email:Smtp:Password`.
- Reset tokens last 2 hours.
- Routes are pinned in `ApiRoutesTests`. Refusals are `BusinessException` codes `WellStrap:Email:<Rule>` with sentences in `en.json`.
- Commits under the owner's name with the usual trailers; nothing pushed without asking.
- No tool installed outside ordinary package restore.

## Review Focus

- A tenant's user asking from the host's address, or the host's user from a tenant's address: nothing is sent to the wrong side, and the answer is still the same page.
- Two users in different tenants with the same email address: each gets only their own tenant's link.
- An address given in another letter case, or with spaces round it, still finds its account.
- A mail service or server that accepts the connection and then hangs: the request ends within a bounded time and the page still answers.
- `Email:Provider` in another letter case (`sendgrid`) is accepted; an unknown word is refused at start naming the two that are known.
- `Email:Smtp:Port` that is not a number, `Email:Smtp:Security` that is not one of the four words: refused at start with the setting named, not a crash later.
- The mail service answering with an error body that is not the JSON expected (an HTML page from something in between): "what it said" is the status and a trimmed start of the body, not a crash.
- The API key must not appear in an exception's message when the request itself fails.
- A user name or organization name with `<`, `&` or a quote in it: escaped in the HTML body, plain in the text body.
- The reset link must be https when `App:SelfUrl` is.

---

### Task 1: Mail settings

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Domain/Settings/EmailSettings.cs`
- Modify: `src/WellheadDynamics.WellStrap.Domain/Settings/ProductionSettings.cs` (site problems include mail's)
- Test: `test/WellheadDynamics.WellStrap.Domain.Tests/Settings/EmailSettingsTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum EmailProvider { None, SendGrid, Smtp }
  public enum EmailSecurity { Auto, StartTls, SslOnConnect, None }
  public sealed record SendGridSettings(string? ApiKey, string Endpoint) { public const string DefaultEndpoint = "https://api.sendgrid.com"; }
  public sealed record SmtpSettings(string? Host, int Port, EmailSecurity Security, string? UserName, string? Password) { public const int DefaultPort = 587; }
  public sealed record EmailSettings(EmailProvider Provider, string? FromAddress, string FromName, SendGridSettings SendGrid, SmtpSettings Smtp)
  {
      public const string DefaultFromName = "WellStrap";
      public bool IsSetUp { get; }                      // Provider is not None
      public bool SendsPasswordInTheClear { get; }      // Smtp, Security None and a user name
      public static EmailSettings From(IConfiguration configuration);   // never throws; anything unreadable becomes its default
      public static IReadOnlyList<string> Problems(IConfiguration configuration);  // sentences; empty when no provider is given
  }
  ```

- [ ] **Step 1: Failing tests.** `Nothing_given_is_not_set_up_and_no_problem` (also with `Email:Smtp:Host` alone given and no provider); `The_provider_must_be_one_of_the_two` (`"Mailer"` → sentence naming `Email:Provider`, `SendGrid` and `Smtp`); `The_provider_is_read_whatever_its_case`; `A_from_address_is_needed_and_must_be_an_address` (missing, `"not an address"`, `"a@"`); `SendGrid_needs_a_key` (sentence contains `Email:SendGrid:ApiKey`); `SendGrid_endpoint_must_be_an_https_address` (`"http://x"`, `"nonsense"`); `Smtp_needs_a_host`; `Smtp_user_name_needs_a_password`; `Smtp_port_and_security_must_be_readable`; `The_other_providers_settings_are_not_asked_for` (SendGrid chosen, no SMTP host → no problem); `Defaults` (endpoint, port 587, security Auto, from name WellStrap); `Values_are_trimmed`; `Security_none_with_a_user_name_sends_the_password_in_the_clear`; `No_problem_sentence_holds_the_key_or_the_password`. In `ProductionSettingsTests`: the site's problems include mail's when a provider is given, and the upgrade command's do not.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.Domain.Tests --filter "EmailSettings|ProductionSettings"`. Expected: does not compile.
- [ ] **Step 3: Implement.** From-address check: `System.Net.Mail.MailAddress.TryCreate` and a dot after the `@`.
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `Mail settings, checked with the other production settings`.

### Task 2: The seam and the two providers

**Files:**
- Modify: `src/WellheadDynamics.WellStrap.Domain/WellheadDynamics.WellStrap.Domain.csproj` (add `MailKit`)
- Create in `src/WellheadDynamics.WellStrap.Domain/Emailing/`: `IMailProvider.cs` (with `OutgoingMail`), `MailNotSentException.cs` (with `MailFaultKind`), `SendGridMail.cs`, `SmtpMail.cs`, `MailProviders.cs`, `WellStrapEmailSender.cs`
- Modify: `src/WellheadDynamics.WellStrap.Domain/WellStrapDomainModule.cs` (remove the `#if DEBUG` replacement; register the sender and `MailProviders`)
- Test in `test/WellheadDynamics.WellStrap.Domain.Tests/Emailing/`: `StandInMailService.cs` (an `HttpMessageHandler`), `FakeSmtpServer.cs`, `SendGridMailTests.cs`, `SmtpMailTests.cs`, `MailProvidersTests.cs`, `WellStrapEmailSenderTests.cs`

**Interfaces:**
- Consumes: `EmailSettings`.
- Produces:
  ```csharp
  public sealed record OutgoingMail(string To, string Subject, string Html, string Text);
  public interface IMailProvider { string Name { get; } Task SendAsync(OutgoingMail mail, CancellationToken cancellationToken = default); }
  public enum MailFaultKind { KeyOrSignInRefused, FromRefused, RecipientRefused, CouldNotReach, TookTooLong, Other }
  public class MailNotSentException : Exception { public MailFaultKind Kind { get; } public string Said { get; } }   // Said never holds a key or password
  public sealed class SendGridMail : IMailProvider { public SendGridMail(EmailSettings settings, HttpClient http); public static readonly TimeSpan Patience = TimeSpan.FromSeconds(20); }
  public sealed class SmtpMail : IMailProvider { public SmtpMail(EmailSettings settings); public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(20); }
  public class MailProviders { public IMailProvider? Current { get; } }   // null when mail is not set up; built from configuration and IHttpClientFactory
  public class WellStrapEmailSender : IEmailSender   // sends through MailProviders.Current; otherwise sends nothing
  ```
  `WellStrapEmailSender` turns a `System.Net.Mail.MailMessage` into `OutgoingMail`: the HTML body and the plain-text alternate view (or a text made by stripping tags when there is none).

- [ ] **Step 1: The two stand-ins** (test only). `StandInMailService`: an `HttpMessageHandler` that records each request (address, headers, body) and answers as told: `202`; `401 {"errors":[{"message":"The provided authorization grant is invalid, expired, or revoked","field":null,"help":null}]}`; `403 {"errors":[{"message":"The from address does not match a verified Sender Identity. …"}]}`; `400 {"errors":[{"message":"Does not contain a valid address.","field":"personalizations.0.to.0.email"}]}`; `502` with an HTML body; never answering. Written from the service's published reference; a comment says so. `FakeSmtpServer`: a `TcpListener` on a free loopback port speaking enough SMTP for MailKit with security `None`: greeting, `EHLO` (advertising `AUTH LOGIN PLAIN`), `AUTH`, `MAIL FROM`, `RCPT TO`, `DATA`, `QUIT`; options for the sign-in it accepts, a from address it refuses with `550 5.7.1 Sender not allowed`, and hanging. Records each message.
- [ ] **Step 2: Failing tests.**
  `SendGridMailTests`: `The_request_is_what_the_service_asks_for` (POST to `{endpoint}/v3/mail/send`; `Authorization: Bearer <key>`; JSON with one personalization to the recipient, `from` email and name from the settings, the subject, `content` with `text/plain` first then `text/html`, `tracking_settings` click and open tracking `enable: false`); `Another_endpoint_is_used_when_given`; `Accepted_is_success`; `A_refused_key` (401 → `KeyOrSignInRefused`, `Said` starts `401` and holds the service's sentence); `A_from_address_it_will_not_send_for` (403 with that sentence → `FromRefused`; any other 403 → `KeyOrSignInRefused`); `A_bad_recipient` (400 whose field names `to` → `RecipientRefused`); `An_answer_that_is_not_the_expected_json` (502 HTML → `Other`, `Said` is the status and at most 200 characters, tags removed); `No_answer_in_time` (→ `TookTooLong` within 5 s with patience shortened); `It_cannot_be_reached` (handler throws `HttpRequestException` → `CouldNotReach`); `The_key_is_in_no_fault` (each failure's `Said`, `Message` and `ToString()`).
  `SmtpMailTests`: `A_message_arrives_as_sent` (envelope, subject, both bodies, from name); `Signs_in_when_a_user_name_is_given_and_not_otherwise`; `A_refused_sign_in` (→ `KeyOrSignInRefused`, `Said` holds `535`); `A_refused_from_address` (→ `FromRefused`, holds `550`); `A_closed_port` (→ `CouldNotReach`); `A_name_that_does_not_exist` (`nowhere.invalid` → `CouldNotReach`); `A_server_that_hangs` (→ `TookTooLong`); `The_password_is_in_no_fault`.
  `MailProvidersTests`: `Email:Provider` `SendGrid` → `SendGridMail`, `Smtp` → `SmtpMail`, absent → null; `Name` is the setting's word.
  `WellStrapEmailSenderTests` (with a recording provider): the message reaches the provider with its recipient, subject, HTML and text; a message with no text view gets one made from its HTML; not set up in Development → nothing sent, the log holds recipient, subject and body; not set up outside Development → nothing sent, one log line with the recipient and no part of the body; a provider's `MailNotSentException` passes through unchanged.
- [ ] **Step 3: Run.** Expected: does not compile.
- [ ] **Step 4: Implement.** SMTP `Auto`: `SslOnConnect` for port 465, `StartTlsWhenAvailable` otherwise. Both providers give up after `Patience`. `SendGridMail` builds its JSON with `System.Text.Json`. `MailProviders` is the only place with a `switch` on the provider. The environment name reaches `WellStrapEmailSender` through `IHostEnvironment` if the domain project can see it, otherwise through configuration (`ASPNETCORE_ENVIRONMENT` / `DOTNET_ENVIRONMENT`); ledger which.
- [ ] **Step 5: Run** the Domain tests and the clock guard. Expected: PASS.
- [ ] **Step 6: Commit** `A seam for sending mail, with two providers behind it`.

### Task 3: The message and the link

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Application/Emailing/PasswordMessage.cs`, `ResetLink.cs`, `WellStrapAccountEmailer.cs`
- Modify: `src/WellheadDynamics.WellStrap.Application/WellStrapApplicationModule.cs` (token lifespan 2 hours; replace the framework's `IAccountEmailer`)
- Test: `test/WellheadDynamics.WellStrap.Domain.Tests/Emailing/PasswordMessageTests.cs`, `ResetLinkTests.cs` (if the Domain tests cannot see Application, put both in `Tenancy.Tests/Emailing/`; ledger it)

**Interfaces:**
- Produces:
  ```csharp
  public sealed record ComposedMessage(string Subject, string Html, string Text);
  public static class PasswordMessage { public const string Subject = "Choose a new WellStrap password";
      public static ComposedMessage Compose(string userName, string organization, string link);
      public static ComposedMessage Test(string siteUrl); }
  public static class ResetLink { public static string For(string selfUrl, string? tenantDomainFormat, string? tenantName, Guid userId, string resetToken, string? returnUrl = null, string? returnUrlHash = null); }
  public static readonly TimeSpan ResetTokensLast = TimeSpan.FromHours(2);   // on PasswordMessage
  ```
  Organization for a host-side user: `"WellStrap"`.

- [ ] **Step 1: Failing tests.** `PasswordMessageTests`: both bodies hold the user name, the organization, the link and "2 hours"; the HTML escapes `<`, `&`, `"` in the user name and organization and the text body does not; the link appears unbroken in the text body on a line of its own; no `<img`, no `http` address other than the link; `Test` names the site's address. `ResetLinkTests`: host user → `https://app.example.test/Account/ResetPassword?userId=…&resetToken=…`; tenant `caprock` with format `{0}.app.example.test` → `https://caprock.app.example.test/Account/ResetPassword?…`; token and return address are URL-encoded; scheme and port follow `App:SelfUrl` (`https://localhost:44355` + `{0}.dev.localhost:44355`); a tenant with no format falls back to the site's address.
- [ ] **Step 2: Run.** Expected: does not compile.
- [ ] **Step 3: Implement** the two static classes, then `WellStrapAccountEmailer : IAccountEmailer, ITransientDependency` with `[Dependency(ReplaceServices = true)]` and `[ExposeServices(typeof(IAccountEmailer))]`: `SendPasswordResetLinkAsync` composes and sends through `IEmailSender` with both bodies; the other interface members throw `NotSupportedException` naming the member (nothing in the product calls them; a test in Task 4 proves the reset path does not). Token lifespan: `Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = PasswordMessage.ResetTokensLast)`.
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `The password message, and a link at the user's own address`.

### Task 4: The pages

**Files:**
- Create: `src/WellheadDynamics.WellStrap.HttpApi.Host/Pages/Account/ForgotPassword.cshtml.cs` (`WellStrapForgotPasswordModel : ForgotPasswordModel`)
- Modify: `Pages/Account/ForgotPassword.cshtml`, `Login.cshtml`, `PasswordResetLinkSent.cshtml`, `ResetPassword.cshtml`; `src/WellheadDynamics.WellStrap.Domain.Shared/Localization/WellStrap/en.json` (new sentences, keys `Email:*` / `Account:*` as the file's style has it)
- Test: `test/WellheadDynamics.WellStrap.HttpApi.Host.Tests/ForgottenPasswordTests.cs`, `RecordingEmailSender.cs`; `TestSettings` gains the mail settings so the test host is "set up"; a second class uses `TestSettings.Override` to take `Email:Provider` away.

**Interfaces:**
- Consumes: `EmailSettings.From(configuration).IsSetUp`, `IEmailSender` (replaced in the test host by `RecordingEmailSender`, which can be told to throw).
- Produces: `WellStrapForgotPasswordModel.MailIsSetUp` (bool, for the page).

- [ ] **Step 1: Failing tests** (`ForgottenPasswordTests`, mail set up):
  - `A_tenants_user_gets_one_message_with_a_link_at_their_own_address_and_can_choose_a_new_password`: create tenant and user with an address; GET the forgot page from the tenant's address, POST the address with the page's antiforgery token; one message to that address; its link's host is the tenant's; GET the link → the reset form; POST a new password → confirmation; the new password signs in (the existing sign-in helper) and the old does not.
  - `A_host_user_gets_a_link_at_the_sites_address`.
  - `An_unknown_address_a_known_one_and_a_failed_send_answer_the_same`: three POSTs; the three response bodies are equal once the antiforgery token is removed; status and redirect target equal; the failed send wrote an Error line naming the address and not the link.
  - `Asking_from_the_wrong_side_sends_nothing`: the tenant user's address POSTed at the host's address → no message.
  - `The_same_address_in_two_tenants_gets_each_tenants_own_link`.
  - `The_address_is_found_whatever_its_case_and_with_spaces_round_it`.
  - `A_link_is_refused_after_two_hours_and_after_use` (the test clock moved 2 h 1 min; then a fresh link used twice): the page shows the "no longer works" state with a way to ask again.
  - `The_sign_in_page_offers_the_link`.
  - `The_check_your_mail_page_says_two_hours`.
  `NoMailTests` (override, no provider): `The_sign_in_page_does_not_offer_the_link`; `The_forgot_page_has_no_form_and_says_the_site_cannot_send_mail`; `Posting_to_it_anyway_sends_nothing_and_shows_the_same_page`.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.HttpApi.Host.Tests --filter "ForgottenPassword|NoMail"`. Expected: FAIL (link at the host's address, different answers, link shown without mail).
- [ ] **Step 3: Implement.** Page model: `OnPostAsync` calls the base inside a try; `UserFriendlyException`, `BusinessException`, `EntityNotFoundException` and anything thrown by sending are caught, sending failures logged at Error with the address and, for a `MailNotSentException`, its `Said`; always redirects to `PasswordResetLinkSent` with the return address. When mail is not set up, GET renders the no-form state and POST does the same without calling the base. Pages as the mockup. If the token clock is the system's and cannot be moved by the test clock, shorten the lifespan in that test through options and ledger a ruling.
- [ ] **Step 4: Run** the whole host test project. Expected: PASS.
- [ ] **Step 5: Commit** `Forgotten password: the same answer whatever happened, and no link without mail`.

### Task 5: The Email page

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Application.Contracts/Emailing/IEmailAppService.cs`, `EmailDtos.cs`; `src/WellheadDynamics.WellStrap.Application/Emailing/EmailAppService.cs`
- Modify: `en.json` (codes `WellStrap:Email:NotSetUp`, `WellStrap:Email:NoAddressOfYourOwn`); `ApiRoutesTests.cs`
- Create: `react/src/features/email/api.ts`, `EmailPage.tsx`, `EmailPage.test.tsx`, test data; modify the router and `AppLayout` (host nav item "Email" for `WellStrap.Tenants`), and their tests
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/Emailing/EmailAppServiceTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public class EmailStatusDto { bool IsSetUp; string? Provider;            // "SendGrid" | "Smtp" | null
      bool HasKey;                                                         // SendGrid
      string? Server; int? Port; string? Security; string? UserName; bool HasPassword;   // Smtp
      string? From; bool SendsPasswordInTheClear; string? YourAddress; }
  public class EmailTestResultDto { bool Sent; string? To; string? Kind; string? Said; }
  public interface IEmailAppService { Task<EmailStatusDto> GetAsync(); Task<EmailTestResultDto> SendTestAsync(); }
  ```
  Routes: `GET /api/app/email`, `POST /api/app/email/send-test`. `Security` is the word in effect (`StartTls` etc., `Auto` resolved for the port). `Kind` is a `MailFaultKind` name.

- [ ] **Step 1: Failing service tests.** `Shows_what_the_site_was_given_and_never_the_key_or_password` (for each provider, serialize the DTO; neither secret's value is anywhere in it); `Not_set_up_says_so`; `Only_the_host_side_may_look` (inside a tenant → refused); `Needs_the_permission_to_manage_tenants` (`Permissions.Deny`); `A_test_goes_to_the_callers_own_address_and_nowhere_else` (recording sender: one message, to the caller); `A_test_that_fails_says_what_the_server_said_and_which_kind` (the provider throws `MailNotSentException` → `Sent` false, `Kind` `KeyOrSignInRefused`, `Said` set); `No_address_of_your_own_is_refused` (`WellStrap:Email:NoAddressOfYourOwn`); `Not_set_up_is_refused` (`WellStrap:Email:NotSetUp`). Route tests for the two routes.
- [ ] **Step 2: Run.** Expected: does not compile.
- [ ] **Step 3: Implement** the service. Run. Expected: PASS.
- [ ] **Step 4: Failing React tests** for each state in `host-email.html`: set up through the mail service ("Twilio SendGrid, over its web API", key "Set (not shown)") and through a mail server (server line, "Set (not shown)"), the button naming the caller's address; after a test that worked; after one that failed (what it said and the sentence for its kind, for each kind); not set up (no button); no address of your own (button off, the line about Users); the clear-text warning line; the nav item shown on the host side with the permission and not inside a tenant.
- [ ] **Step 5: Implement** the page and nav. `npx vitest run`, `npx tsc -b` (then `git checkout react/tsconfig.tsbuildinfo`). Expected: PASS, no type errors.
- [ ] **Step 6: Look at it.** Render each state to HTML with the temporary shots test, build, and view in headless Chrome beside the mockup. Delete the temporary test.
- [ ] **Step 7: Commit** `The host side's Email page: what mail is set up, and a test message`.

### Task 6: Guides and records

**Files:** `docs/operations/production-settings.md` (settings table, refusals), `docs/operations/deploying-to-shared-hosting.md` (a mail step; four rows in "When it goes wrong"; "Not covered here" loses email), `docs/first-run.md` (where a developer finds the link), `docs/operations/readiness-review.md` (gap 4), `docs/superpowers/specs/2026-12-07-wellstrap-design.md` (stage row), `README.md` if it lists what is not yet done.

- [ ] **Step 1: Write.** Every setting name and message quoted is checked against the code with `grep`.
- [ ] **Step 2: Commit** `Stage 29: guides for mail`.

### Task 7: Whole-branch check

- [ ] **Step 1:** `dotnet ef migrations has-pending-model-changes`. Expected: none.
- [ ] **Step 2:** `dotnet test` (whole suite, alone, background). Expected: all pass.
- [ ] **Step 3:** By hand: the site as Production with `Email:Provider=SendGrid` and no key refuses to start with the sentence; with no `Email:*` it starts.
- [ ] **Step 4:** Self-review against the spec and the Review Focus; fix Critical and Important findings test-first; report rulings and deferred minors; ask before pushing.

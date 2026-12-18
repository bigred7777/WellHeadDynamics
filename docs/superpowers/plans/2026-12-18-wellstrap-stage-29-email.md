# Stage 29: Email For Forgotten Passwords — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A site given a mail server sends the forgotten-password message to the right address with a link at the user's own address; a site given none says so and does not offer the link; the host administrator can see the state of mail and send a test.

**Architecture:** Mail settings are read from configuration into one record and checked with the other production settings. One sender implements the framework's `IEmailSender`: over SMTP (MailKit) when a server is given, sending nothing otherwise. The framework's account emailer and forgot-password page model are replaced by WellStrap's, which compose the message, build the link from the tenant's address, and answer the same whatever happened. A host-only application service backs a new Email page in the web app.

**Tech Stack:** .NET 11, ABP 11.0.1 (Emailing, Account), MailKit, Razor pages, React 19 + TanStack Query, xUnit + Shouldly, Vitest + msw.

**Spec:** `docs/superpowers/specs/2026-12-18-wellstrap-stage-29-email-design.md`. Mockups: `docs/mockups/stage-29/`.

## Global Constraints

- No password, reset link or message body in any log outside development. In development the whole message may be logged.
- The Email page and its API never return the password.
- The test message goes only to the caller's own address.
- The forgot-password answer is the same for an unknown address, a known one, and a failed send.
- No real company, agency, form, state or equipment maker named in code, copy or docs. Example addresses use `example.com` / `.example`.
- Nothing from the research data.
- Settings names exactly as the spec's section 5: `Email:Host`, `Email:Port`, `Email:Security`, `Email:UserName`, `Email:Password`, `Email:FromAddress`, `Email:FromName`.
- Reset tokens last 2 hours.
- Routes are pinned in `ApiRoutesTests`. Refusals are `BusinessException` codes `WellStrap:Email:<Rule>` with sentences in `en.json`.
- Commits under the owner's name with the usual trailers; nothing pushed without asking.
- No tool installed outside ordinary package restore.

## Review Focus

- A tenant's user asking from the host's address, or the host's user from a tenant's address: nothing is sent to the wrong side, and the answer is still the same page.
- Two users in different tenants with the same email address: each gets only their own tenant's link.
- An address given in another letter case, or with spaces round it, still finds its account.
- A mail server that accepts the connection and then hangs: the request ends within a bounded time and the page still answers.
- `Email:Port` that is not a number, `Email:Security` that is not one of the four words: refused at start with the setting named, not a crash later.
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
  public enum EmailSecurity { Auto, StartTls, SslOnConnect, None }
  public sealed record EmailSettings(string? Host, int Port, EmailSecurity Security, string? UserName, string? Password, string? FromAddress, string FromName)
  {
      public const int DefaultPort = 587; public const string DefaultFromName = "WellStrap";
      public bool IsSetUp { get; }                      // Host given
      public bool SendsPasswordInTheClear { get; }      // Security None and a user name
      public static EmailSettings From(IConfiguration configuration);   // never throws; unreadable port/security become defaults
      public static IReadOnlyList<string> Problems(IConfiguration configuration);  // sentences; empty when no host
  }
  ```

- [ ] **Step 1: Failing tests.** `Nothing_given_is_not_set_up_and_no_problem`; `A_host_alone_needs_a_from_address` (sentence contains `Email:FromAddress`); `A_from_address_must_be_an_address` (`"not an address"`, `"a@"`); `A_user_name_needs_a_password` (sentence contains `Email:Password`, not the user name's value); `Port_and_security_must_be_readable` (`Email:Port = "abc"` → problem naming `Email:Port`; `Email:Security = "tls"` → problem naming `Email:Security` and listing the four words); `Defaults` (port 587, security Auto, from name WellStrap); `Values_are_trimmed`; `Security_none_with_a_user_name_sends_the_password_in_the_clear`; `No_problem_sentence_holds_the_password`. In `ProductionSettingsTests`: the site's problems include mail's when a host is given, and the upgrade command's do not.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.Domain.Tests --filter "EmailSettings|ProductionSettings"`. Expected: does not compile.
- [ ] **Step 3: Implement.** From-address check: `System.Net.Mail.MailAddress.TryCreate` and a dot after the `@`.
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `Mail settings, checked with the other production settings`.

### Task 2: Sending

**Files:**
- Modify: `src/WellheadDynamics.WellStrap.Domain/WellheadDynamics.WellStrap.Domain.csproj` (add `MailKit`)
- Create: `src/WellheadDynamics.WellStrap.Domain/Emailing/SmtpMail.cs`, `MailFault.cs`, `WellStrapEmailSender.cs`
- Modify: `src/WellheadDynamics.WellStrap.Domain/WellStrapDomainModule.cs` (remove the `#if DEBUG` replacement; register `WellStrapEmailSender` as `IEmailSender`)
- Test: `test/WellheadDynamics.WellStrap.Domain.Tests/Emailing/FakeSmtpServer.cs`, `SmtpMailTests.cs`, `MailFaultTests.cs`, `WellStrapEmailSenderTests.cs`

**Interfaces:**
- Consumes: `EmailSettings`.
- Produces:
  ```csharp
  public static class SmtpMail { public static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
      public static Task SendAsync(EmailSettings settings, MailMessage message, CancellationToken cancellationToken = default); }
  public enum MailFaultKind { SignInRefused, FromRefused, RecipientRefused, CouldNotConnect, ServerNotFound, TookTooLong, Other }
  public sealed record MailFault(MailFaultKind Kind, string ServerSaid) { public static MailFault From(Exception exception); }
  public class WellStrapEmailSender : IEmailSender   // sends via SmtpMail when set up; otherwise sends nothing
  ```
  `MailFault.ServerSaid` never contains the password.

- [ ] **Step 1: `FakeSmtpServer`** (test only): a `TcpListener` on a free loopback port speaking enough SMTP for MailKit with `EmailSecurity.None`: greeting, `EHLO` (advertising `AUTH LOGIN PLAIN`), `AUTH`, `MAIL FROM`, `RCPT TO`, `DATA`, `QUIT`. Options: the user name and password it accepts; a from address it refuses with `550 5.7.1 Sender not allowed`; `Hang` (accept and never answer). Records each message's envelope and raw data.
- [ ] **Step 2: Failing tests.** `SmtpMailTests`: `A_message_arrives_as_sent` (envelope from/to, subject, both bodies present, from name); `Signs_in_when_a_user_name_is_given` and `Does_not_when_none_is`; `A_refused_sign_in_says_what_the_server_said` (`MailFault.From` → `SignInRefused`, `ServerSaid` contains `535`); `A_refused_from_address` (→ `FromRefused`, contains `550`); `A_closed_port_and_an_unknown_name_are_told_apart` (→ `CouldNotConnect`; host `nowhere.invalid` → `ServerNotFound`); `A_server_that_hangs_is_given_up_on` (with `Patience` overridden to 1 s in the test → `TookTooLong` within 5 s); `No_fault_holds_the_password`. `WellStrapEmailSenderTests`: not set up, Development → nothing sent, the log holds the subject, recipient and body; not set up, Production → nothing sent, one log line with the recipient and neither subject's link nor body; set up → `SmtpMail` receives it with the settings' from line.
- [ ] **Step 3: Run.** Expected: does not compile.
- [ ] **Step 4: Implement.** `Auto`: `SslOnConnect` for port 465, `StartTlsWhenAvailable` otherwise. Timeout from `Patience` on connect and on the whole send. `WellStrapEmailSender` takes `IConfiguration`, `IHostEnvironment` (or the environment name through options if the domain cannot see hosting: ledger the choice), `ILogger`.
- [ ] **Step 5: Run** the Domain tests. Expected: PASS. Run the guard `OnlyTheTenantClockReadsTheClock`. Expected: PASS (no clock read added).
- [ ] **Step 6: Commit** `One mail sender: over SMTP when a server is given, nothing otherwise`.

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
- Test: `test/WellheadDynamics.WellStrap.HttpApi.Host.Tests/ForgottenPasswordTests.cs`, `RecordingEmailSender.cs`; `TestSettings` gains the mail settings so the test host is "set up"; a second class uses `TestSettings.Override` with no `Email:Host`.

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
  `NoMailTests` (override, no host): `The_sign_in_page_does_not_offer_the_link`; `The_forgot_page_has_no_form_and_says_the_site_cannot_send_mail`; `Posting_to_it_anyway_sends_nothing_and_shows_the_same_page`.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.HttpApi.Host.Tests --filter "ForgottenPassword|NoMail"`. Expected: FAIL (link at the host's address, different answers, link shown without mail).
- [ ] **Step 3: Implement.** Page model: `OnPostAsync` calls the base inside a try; `UserFriendlyException`, `BusinessException`, `EntityNotFoundException` and anything thrown by sending are caught, sending failures logged at Error with the address and `MailFault.From(ex).ServerSaid`; always redirects to `PasswordResetLinkSent` with the return address. When mail is not set up, GET renders the no-form state and POST does the same without calling the base. Pages as the mockup. If the token clock is the system's and cannot be moved by the test clock, shorten the lifespan in that test through options and ledger a ruling.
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
  public class EmailStatusDto { bool IsSetUp; string? Server; int Port; string Security; string? UserName; bool HasPassword; string? From; bool SendsPasswordInTheClear; string? YourAddress; }
  public class EmailTestResultDto { bool Sent; string? To; string? Kind; string? ServerSaid; }
  public interface IEmailAppService { Task<EmailStatusDto> GetAsync(); Task<EmailTestResultDto> SendTestAsync(); }
  ```
  Routes: `GET /api/app/email`, `POST /api/app/email/send-test`. `Security` is the word in effect (`StartTls` etc., `Auto` resolved for the port).

- [ ] **Step 1: Failing service tests.** `Shows_what_the_site_was_given_and_never_the_password` (serialize the DTO; the password's value is nowhere in it); `Not_set_up_says_so`; `Only_the_host_side_may_look` (inside a tenant → refused); `Needs_the_permission_to_manage_tenants` (`Permissions.Deny`); `A_test_goes_to_the_callers_own_address_and_nowhere_else` (recording sender: one message, to the caller); `A_test_that_fails_says_what_the_server_said_and_which_kind` (sender throws a refused sign-in → `Sent` false, `Kind` `SignInRefused`, `ServerSaid` set); `No_address_of_your_own_is_refused` (`WellStrap:Email:NoAddressOfYourOwn`); `Not_set_up_is_refused` (`WellStrap:Email:NotSetUp`). Route tests for the two routes.
- [ ] **Step 2: Run.** Expected: does not compile.
- [ ] **Step 3: Implement** the service. Run. Expected: PASS.
- [ ] **Step 4: Failing React tests** for each state in `host-email.html`: set up (server line, "Set (not shown)", button names the caller's address); after a test that worked; after one that failed (the server's words and the sentence for its kind, for each of the four usual kinds and `Other`); not set up (no button); no address of your own (button off, the line about Users); the clear-text warning line; the nav item shown on the host side with the permission and not inside a tenant.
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
- [ ] **Step 3:** By hand: the site as Production with `Email:Host` and no from address refuses to start with the sentence; with no `Email:*` it starts.
- [ ] **Step 4:** Self-review against the spec and the Review Focus; fix Critical and Important findings test-first; report rulings and deferred minors; ask before pushing.

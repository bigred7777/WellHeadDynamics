# Stage 34: Reports by Mail on a Schedule Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Each tenant user can have WellStrap mail them the Today page each morning and any report daily, weekly or monthly, worked out as them, sent by the site itself and never twice.

**Architecture:** Pure rules in Domain decide when a scheduled mail is due and what period a report covers. Two tenant-owned entities hold what is scheduled and the record of sends. An Application-layer runner, given the moment, deals with every due slot of the current tenant: it puts the owner's identity on, asks `ITodayAppService` or `ReportRunner` exactly as a request would, builds the message and hands it to `IEmailSender`. A five-minute background worker in the host calls the runner for each tenant. The web app gains My mail, a dialog, "Mail me this" and a Setup page.

**Tech Stack:** ABP 11.0.1 (entities, settings, `AsyncPeriodicBackgroundWorkerBase`, `ICurrentPrincipalAccessor`, `IUserClaimsPrincipalFactory`), EF Core (one migration, two tables), xUnit + Shouldly, React 19 + TanStack Query/Router, Vitest + msw.

**Spec:** `docs/superpowers/specs/2026-12-23-wellstrap-stage-34-scheduled-mail-design.md`. Mockups: `docs/mockups/stage-34/`.

## Global Constraints

- A message holds only what its reader may see on screen: it is produced by the same services, with the reader as the current user.
- A slot is marked dealt with, and saved, before its message is handed to the mail sender.
- Catch-up window 12 hours; "Sent late" past 15 minutes; only the latest slot; one retry at least an hour after a failure.
- Hours 0–23 on the tenant's clock; at most 20 scheduled mails a person; at least one weekday for a daily Today.
- Report lines in a message: 50. Today lines per card: as the page (5).
- The record never holds a message body, and no reason longer than a sentence. Nothing a mail service said beyond its kind.
- Nothing is sent, and no slot is recorded, while the site has no mail provider or the tenant's switch is off.
- All text put into HTML is encoded.
- The worker does not run in tests; tests call the runner with the moment they choose.
- Every new app-service method listed or walked in `EveryServiceMethodTests`; every route pinned in `ApiRoutesTests`.
- `git checkout react/tsconfig.tsbuildinfo` after `npx tsc -b`. Test filters use `FullyQualifiedName~`.
- Ask before pushing or opening a pull request.

## Review Focus

1. A person's access changes between scheduling and sending: the message follows the access at sending.
2. The site wakes after two days: one message for the latest slot if it is within 12 hours, otherwise one "missed" record; never one per slot passed.
3. The runner runs twice in the same minute: one message.
4. A lease, operator or route a report was narrowed to has since been deleted: not sent, with a reason, and no exception escaping to stop the other mails.
5. One mail's failure (mail service down, a report throwing) does not stop the rest of the tenant's, or the next tenant's.

---

### Task 1: When a mail is due, and what a report covers

**Files:**
- Create: `Domain.Shared/ScheduledMail/ScheduledMailEnums.cs` + `ScheduledMailConsts.cs`, `Domain/ScheduledMail/MailSchedule.cs`, `Domain/ScheduledMail/ReportPeriod.cs`
- Test: `test/…Domain.Tests/ScheduledMail/MailScheduleTests.cs`, `ReportPeriodTests.cs`

**Interfaces:**
- Produces:
  - `enum ScheduledMailKind { Today = 0, Report = 1 }`, `enum MailFrequency { Daily = 0, Weekly = 1, Monthly = 2 }`, `[Flags] enum MailDays { None = 0, Monday = 1, Tuesday = 2, Wednesday = 4, Thursday = 8, Friday = 16, Saturday = 32, Sunday = 64, Weekdays = 31, Every = 127 }`, `enum MailOutcome { Sent = 0, SentLate = 1, NotSent = 2, Missed = 3, SkippedEmpty = 4 }`.
  - `ScheduledMailConsts`: `MaxPerUser = 20`, `CatchUpHours = 12`, `LateMinutes = 15`, `RetryAfterMinutes = 60`, `ReportLines = 50`, `RecordDaysShown = 30`, `RecordDaysKept = 90`, `DefaultHour = 6`.
  - `record MailSchedule(MailFrequency Frequency, int Hour, MailDays Days)` with `DateTime? LatestSlot(DateTime localNow, TimeZoneInfo zone)` (the latest due moment at or before `localNow`, as tenant wall-clock time; looks back at most 35 days), `DateTime NextSlot(DateTime localNow, TimeZoneInfo zone)`, `string InWords()` ("Weekdays at 6:00 AM", "Every day at 5:00 AM", "Mon, Wed and Fri at 6:00 AM", "Weekly, Monday at 6:00 AM", "Monthly, on the 1st at 6:00 AM"). For Weekly, `Days` holds the one day; for Monthly it is ignored. An hour skipped by a clock change is due at the next hour; a repeated hour is one slot.
  - `static (DateOnly From, DateOnly To) ReportPeriod.For(ReportDatesKind dates, MailFrequency frequency, DateOnly sentOn)` where `ReportDatesKind { None, Range, AsOf, Month }` is a Domain.Shared enum mirroring the report framework's kinds.

- [ ] **Step 1: Failing tests.** Slots: weekdays at 6 asked on a Saturday gives Friday 6:00; asked Monday 5:59 gives Friday; Monday 6:00 gives Monday. Weekly Monday; monthly the 1st, asked on the 1st at 5:59 gives last month's. Next slot for each. Spring forward in `America/Chicago` (2:00 does not exist on 2026-03-08): a 2 AM mail is due at 3:00 that day. Fall back (1:00 twice on 2026-11-01): one slot. `Days = None` daily has no slot. In words, each form. Periods: range daily = yesterday..yesterday; weekly = sentOn−7..sentOn−1; monthly = last month's first to last; as-of = sentOn; month = the month of sentOn−1, monthly = last month; none = sentOn..sentOn.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.Domain.Tests --filter "FullyQualifiedName~ScheduledMail"` — Expected: does not compile.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** — Expected: pass.
- [ ] **Step 5: Commit** `Stage 34: when a scheduled mail is due, and what a report covers`

### Task 2: What is scheduled, and the record

**Files:**
- Create: `Domain/ScheduledMail/ScheduledMail.cs`, `MailSend.cs`, `ScheduledMailManager.cs`, `ScheduledMailSwitch.cs`
- Modify: `EntityFrameworkCore/…/WellStrapDbContext.cs` (`WsScheduledMails`, `WsMailSends`), new migration `AddScheduledMail`, `Domain/Settings/*` (`WellStrap.ScheduledMail.Enabled`, default on), error codes + `en.json`
- Test: `test/…Tenancy.Tests/ScheduledMail/ScheduledMailManagerTests.cs`

**Interfaces:**
- Produces:
  - `ScheduledMail : FullAuditedAggregateRoot<Guid>, IMultiTenant`: `UserId`, `Kind`, `ReportKey?`, `ReportChoices` (owned value: `OperatorId, LeaseId, BatteryId, RouteId, ForemanId, SuperintendentId, WellId, RecordId` all `Guid?`, `Option` string?), `Frequency`, `Hour`, `Days`, `SkipEmpty`, `DealtWithThrough` (`DateTime?`, tenant wall clock: the latest slot dealt with), `RetryOf` (`DateTime?` the slot whose send failed and is owed one retry), `RetryNotBefore` (`DateTime?` UTC). Methods `MailSchedule Schedule`, `void DealWith(DateTime slot)`, `void OweRetry(DateTime slot, DateTime notBeforeUtc)`, `void RetryDone()`.
  - `MailSend : CreationAuditedEntity<Guid>, IMultiTenant`: `ScheduledMailId`, `UserId`, `What` (string: "Today" or the report's title), `Slot` (`DateTime?`; null for Send now), `AtUtc`, `Outcome`, `Note` (≤ 200).
  - `ScheduledMailManager`: `Task<ScheduledMail> CreateAsync(Guid userId, ScheduledMailValues values)`, `UpdateAsync(ScheduledMail, ScheduledMailValues)`; `record ScheduledMailValues(ScheduledMailKind Kind, string? ReportKey, ReportChoices Choices, MailFrequency Frequency, int Hour, MailDays Days, bool SkipEmpty)`. A new mail's `DealtWithThrough` is its latest slot at creation, so nothing from before it existed is sent.
  - `ScheduledMailSwitch : ITransientDependency { Task<bool> IsOnAsync(); Task SetAsync(bool on); }`.
  - Errors `WellStrap:ScheduledMail:` `TooMany` ("You can have at most 20 scheduled mails."), `Duplicate` ("You already have this scheduled at that time."), `HourOutOfRange`, `NoDay` ("Choose at least one day."), `OneDay` ("A weekly mail is sent on one day."), `ReportRequired`, `TenantOnly`.

- [ ] **Step 1: Failing tests.** Create Today weekdays at 6; the 21st is refused; the same thing at the same time twice is refused and at another hour is allowed; hour −1 and 24 refused; daily with no day refused; weekly with two days refused; a report without a key refused; Today with a key has it dropped; a new mail has nothing owed; update changes the schedule and resets what is owed to the new schedule's latest slot; the switch defaults on, per tenant; one tenant's mails are not another's; a dedicated tenant's are in its own database.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~ScheduledMailManager"` — Expected: does not compile.
- [ ] **Step 3: Implement**; `dotnet ef migrations add AddScheduledMail`; indexes on `(TenantId, UserId)` and on `MailSend (ScheduledMailId, AtUtc)`.
- [ ] **Step 4: Run** the filter; `dotnet ef migrations has-pending-model-changes` (none) — Expected: pass.
- [ ] **Step 5: Commit** `Stage 34: scheduled mails and the record of sends`

### Task 3: The messages

**Files:**
- Create: `Application/ScheduledMail/MailMessages.cs`, `TenantAddress.cs`
- Test: `test/…Tenancy.Tests/ScheduledMail/MailMessagesTests.cs` (plain unit tests; no tenant needed)

**Interfaces:**
- Consumes: `TodayDto`, `ReportResultDto`, `TodayLimitsDto`.
- Produces: `record BuiltMail(string Subject, string Html, string Text, string Summary, bool IsEmpty)`; `static BuiltMail MailMessages.Today(TodayDto today, string organization, string siteAddress)`; `static BuiltMail MailMessages.Report(ReportResultDto result, int totalLines, string organization, string reportAddress, string myMailAddress)`; `TenantAddress : ITransientDependency { string Root(); string Report(string key, RunReportDto choices, DateOnly? from, DateOnly? to); string MyMail(); }` built as `ResetLink` builds a tenant's address (site scheme, tenants' host), under `/app`.
- Card titles and sentences are the Today page's, exactly (Task 4 of stage 33). Summary: "25 things across 212 wells", "nothing to show", "9 lines", "No lines".

- [ ] **Step 1: Failing tests.** Today: subject with things and wells, singular forms, and "nothing to show"; each card's count, sentence, lines, mark "over 7 days", "and 1 more"; an empty card's "Nothing to show."; only the cards given; the button's address; the foot; the text form has the same facts and no tags. Report: subject "{title}, {dates} · {organization}" for a range, an as-of date, a month and no dates; choices in words; group headings; 50 of 73 lines and "and 23 more lines"; totals of every line; "No lines."; a null cell is empty; numbers as the screen formats them; the button's address carries the choices and `run=1`. Both: a name with `<script>` and `&` in it is encoded in the HTML and plain in the text; addresses are the tenant's own host.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~MailMessages"` — Expected: does not compile.
- [ ] **Step 3: Implement.** Inline styles only (mail programs drop style sheets); tables for layout.
- [ ] **Step 4: Run** — Expected: pass.
- [ ] **Step 5: Commit** `Stage 34: the Today message and the report message`

### Task 4: The runner

**Files:**
- Create: `Application/ScheduledMail/ScheduledMailRunner.cs`, `AsUser.cs`
- Modify: `test/…Tenancy.Tests/WellStrapTenancyTestModule.cs` (a recording `IEmailSender`, as the host tests have), `test/…Host.Tests` (one test with real roles)
- Test: `test/…Tenancy.Tests/ScheduledMail/ScheduledMailRunnerTests.cs`, `test/…Host.Tests/ScheduledMailAsThePersonTests.cs`

**Interfaces:**
- Consumes: Tasks 1–3, `ITodayAppService`, `ReportRunner.RowsAsync`/`RunAsync`, `IEmailSender`, `EmailSettings`, `TenantClock`.
- Produces: `ScheduledMailRunner : ITransientDependency` with `Task<int> RunDueAsync(DateTime utcNow)` (the current tenant; returns messages handed to the sender), `Task<MailSend> SendNowAsync(ScheduledMail mail, DateTime utcNow)`, `Task<int> RunEveryTenantAsync(DateTime utcNow)` (host tenants list, each under `ICurrentTenant.Change`, each in its own unit of work, one tenant's failure logged and the next still run), `Task<int> ForgetOldAsync(DateTime utcNow)`.
  - `AsUser : ITransientDependency { Task<IDisposable?> BecomeAsync(Guid userId); }` — null when the user does not exist or is not active; otherwise the principal the sign-in would give (id, name, email, tenant, roles), set through `ICurrentPrincipalAccessor.Change`.
- Notes, exact: "The user is not active.", "The user has no address.", "You may no longer run this report.", "This report no longer exists.", "Something this report was narrowed to no longer exists.", "The mail service refused the message." / "The mail service did not answer." / "The message could not be sent." (by `MailFaultKind`), "The site was not running at {h:mm tt}.", "Second try. {summary}".

- [ ] **Step 1: Failing tests** (runner given the moment; mails created with their `DealtWithThrough` set back by the test). On time: one message to the owner's address, record Sent with the summary, slot dealt with. Run again the same minute: nothing. 16 minutes late: Sent late with the note. 12 hours 1 minute late: Missed, nothing sent. Two days stopped: one record, not several. Marked before sending: a sender that throws leaves the slot dealt with, a NotSent record, and a retry owed; the retry is not made at 59 minutes and is at 60, worked out afresh, noted "Second try."; a second failure ends it. Skip-empty Today with nothing: SkippedEmpty, nothing sent; without the choice it is sent saying nothing to show. Switch off: nothing sent, nothing recorded, and turning it on again does not send what passed. No provider: the same. A report mail covers the right period and its button carries the choices. A user limited to one route gets only that route's wells in Today and in a report; with `JobCosts` denied the Failures mail has no figure; a report whose data permission is denied is NotSent "You may no longer run this report."; a report narrowed to a deleted lease is NotSent with its note and the tenant's other mail still goes. User not active; user with no address. Two tenants due at once: each gets its own, to its own user, with its own organization named; a dedicated tenant's mail is sent and recorded in its own database. Send now: sent, recorded with no slot, slot bookkeeping untouched. Records older than 90 days are forgotten.
  Host test, real roles: a user whose role has Wells and Reports but not Job costs is mailed Failures with the job cost column empty; a user with no roles is NotSent.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~ScheduledMailRunner"` — Expected: does not compile.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the Tenancy filter and the Host test — Expected: pass.
- [ ] **Step 5: Commit** `Stage 34: the runner sends what is due, as the person, once`

### Task 5: My mail and Setup, over the API

**Files:**
- Create: `Application.Contracts/ScheduledMail/ScheduledMailDtos.cs`, `IMyMailAppService.cs`, `IScheduledMailAdminAppService.cs`, `Application/ScheduledMail/MyMailAppService.cs`, `ScheduledMailAdminAppService.cs`, a handler removing a deleted user's scheduled mail
- Modify: `ApiRoutesTests.cs`, `EveryServiceMethodTests.cs`
- Test: `test/…Tenancy.Tests/ScheduledMail/MyMailAppServiceTests.cs`, `ScheduledMailAdminTests.cs`

**Interfaces:**
- `IMyMailAppService` (`[Authorize]`, tenant only): `GetAsync()` → `MyMailDto { bool MailIsSetUp; bool SwitchIsOn; string Address; string ZoneText; List<ScheduledMailDto> Scheduled; List<MailSendDto> Sent; List<ReportChoiceForMailDto> Reports }`; `CreateAsync(SaveScheduledMailDto)`, `UpdateAsync(Guid id, SaveScheduledMailDto)`, `DeleteAsync(Guid id)`, `SendNowAsync(Guid id)` → `MailSendDto`. `ScheduledMailDto { Id; Kind; ReportKey; What; ChoicesText; WhenText; CoversText; NextText; Frequency; Hour; Days; SkipEmpty }`. Only one's own: another's id is not found.
- `IScheduledMailAdminAppService` (`[Authorize(WellStrapPermissions.Setup)]`): `GetAsync()` → `{ bool IsOn; bool MailIsSetUp; List<{ Id; UserName; UserIsActive; What; WhenText; LastText }> Everyone }`, `SetAsync(bool on)`, `StopAsync(Guid id)`.
- Routes: `GET/POST /api/app/my-mail`, `PUT/DELETE /api/app/my-mail/{id}`, `POST /api/app/my-mail/{id}/send-now`, `GET /api/app/scheduled-mail-admin`, `POST /api/app/scheduled-mail-admin/set`, `POST /api/app/scheduled-mail-admin/{id}/stop` (as ABP names them; the routes test pins what it produces).

- [ ] **Step 1: Failing tests.** One's own list, next times and words; create, change, stop; another user's mail is not found for get/change/stop/send-now; scheduling a report needs Reports and its data permission, and a report needing a well is refused without one; the reports offered are those the person may run that need no well or record; Send now when mail is not set up is refused with a sentence; the host side is refused; admin sees everyone's, never a message, stops one, flips the switch; without Setup refused; deleting a user removes their scheduled mail and keeps the record.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~MyMailAppService|FullyQualifiedName~ScheduledMailAdmin"` — Expected: does not compile.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the filter, `EveryServiceMethod`, Host `ApiRoutes` — Expected: pass.
- [ ] **Step 5: Commit** `Stage 34: My mail and the Setup page's service`

### Task 6: The worker, and the guides

**Files:**
- Create: `HttpApi.Host/ScheduledMail/ScheduledMailWorker.cs`
- Modify: `WellStrapHttpApiHostModule.cs` (add the worker unless `ScheduledMail:Worker` is `false`; the host test settings set it false), `docs/operations/deploying-to-shared-hosting.md` (a step: keep the site awake by requesting `/health-status` every ten minutes, with the host's own scheduled-task feature if it has one or any outside service; what happens without), `production-settings.md`, `first-run.md` (step 33), `readiness-review.md`
- Test: `test/…Host.Tests/ScheduledMailWorkerTests.cs`

**Interfaces:**
- `ScheduledMailWorker : AsyncPeriodicBackgroundWorkerBase`, period 5 minutes; each turn calls `RunEveryTenantAsync(clock.UtcNow)` and, once a day, `ForgetOldAsync`. Any exception is logged and the next turn still runs.

- [ ] **Step 1: Failing tests.** The worker's one turn, called directly, sends a due mail for a tenant and records it; with a runner that throws, the turn does not throw; the worker is not registered when the setting is false.
- [ ] **Step 2: Run** Host `--filter "FullyQualifiedName~ScheduledMailWorker"` — Expected: does not compile.
- [ ] **Step 3: Implement**, write the guides.
- [ ] **Step 4: Run** the filter; start the site by hand in Development with the Log mail provider, schedule a Today mail through the API for the current hour's slot set back, and see the message in the log within one turn (worker period shortened by setting for this check). Expected: the message in the log, once.
- [ ] **Step 5: Commit** `Stage 34: the worker, and keeping the site awake`

### Task 7: The web pages

**Files:**
- Create: `react/src/features/my-mail/api.ts`, `MyMailPage.tsx`, `ScheduleDialog.tsx`, `testData.ts`, tests; `react/src/features/setup/ScheduledMailPage.tsx` + test
- Modify: `routes/router.tsx` (`/my-mail`, `/setup/scheduled-mail`), `components/layout/AppLayout.tsx` (My mail beside the signed-in name, tenants only), `features/setup/SetupLayout.tsx`, `features/reports/ReportPage.tsx` ("Mail me this" once run, when mail is set up and on), `test/render.tsx` paths

- [ ] **Step 1: Failing tests.** My mail: the scheduled list with what, when, covers, next; the record with outcomes and notes; Add → Today with weekdays, hour, skip-empty; Add → a report from those offered, weekly with a day, monthly; Change; Stop asks first; Send now shows the outcome; a refusal's sentence is shown; the two nothing-is-sent states replace Add. Report page: "Mail me this" opens the dialog with the report and its choices and without its dates; absent before the report is run, on the host side, and when mail is off. Setup page: the switch, everyone's list, Stop. Top bar: My mail for a tenant's user, not on the host side.
- [ ] **Step 2: Run** `npx vitest run src/features/my-mail src/features/setup/ScheduledMailPage.test.tsx` — Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `npx vitest run`, `npx tsc -b` — Expected: pass, clean.
- [ ] **Step 5: Commit** `Stage 34: My mail, Mail me this, and Scheduled mail under Setup`

### Task 8: The whole thing looked at

- [ ] **Step 1:** Look at My mail, the dialog (both kinds), the Setup page, and both messages (the HTML the builder makes, opened in headless Chrome) against the mockups; temporary `react/src/zz-shots.test.tsx` and a temporary test writing the two messages to `/tmp/shots`, both deleted after.
- [ ] **Step 2:** `dotnet ef migrations has-pending-model-changes` — none.
- [ ] **Step 3:** Full `dotnet test` (nothing edited while it runs) and `npx vitest run` — Expected: six `Passed!` lines; all web tests pass.
- [ ] **Step 4: Commit** anything the look turned up, with its test.

# Stage 28: Putting It On Shared Windows Hosting — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A written path from a fresh shared-hosting account to a signed-in administrator, a one-command upgrade of the hosted database, and a daily log that is not mostly the site asking after its own health.

**Architecture:** One Serilog filter in the host, applied outside development where the logger is built. One PowerShell script that wraps the published upgrade command. One guide, linked from the README and the settings guide.

**Tech Stack:** .NET 11, Serilog, xUnit + Shouldly, PowerShell 5.1+ (script only), Markdown.

**Spec:** `docs/superpowers/specs/2026-12-18-wellstrap-stage-28-shared-hosting-design.md`

## Global Constraints

- No real hosting company, agency, form, state or equipment maker is named in code, copy or docs. The guide says "your host" and "the control panel"; the marked last section describes where things usually are, without a company's name.
- Nothing from the research data in the repository.
- No secret in any committed file. Example settings use placeholders in angle brackets.
- No hosting login anywhere: no publish profile.
- Commits under the owner's name with the usual trailers; nothing is pushed without asking.
- The guide says at its head that it has not been followed start to finish on a fresh account.
- No tool is installed outside the package registries' ordinary restore. PowerShell is not installed here; the script is unproved from the build side and the report says so.

## Review Focus

- A health answer that failed (status 400 or above, or logged at Warning or above) must still reach the log.
- An ordinary request whose address merely contains the health path as a later part (`/app/health-status-report`) must not be quietened.
- In development the log is exactly as before.
- The script must remove its temporary folder when the upgrade command fails, and must not leave the password in the environment of the calling shell.
- The script must not echo the settings file or the password.

---

### Task 1: Quieter logs

**Files:**
- Create: `src/WellheadDynamics.WellStrap.HttpApi.Host/HealthChecks/HealthQuestions.cs`
- Modify: `src/WellheadDynamics.WellStrap.HttpApi.Host/Program.cs` (inside `UseSerilog`)
- Test: `test/WellheadDynamics.WellStrap.HttpApi.Host.Tests/HealthQuestionsTests.cs`

**Interfaces:**
- Produces: `public static class HealthQuestions` with
  `public const string Path = "/health-status";`
  `public static bool IsRoutine(LogEvent logEvent)` and
  `public static LoggerConfiguration Quieten(LoggerConfiguration configuration, string? environmentName)`.

- [ ] **Step 1: Capture what the site really writes.** Run the built host as Production with no database (the settings used in stage 27's rehearsal) and an extra file sink using `Serilog.Formatting.Json.JsonFormatter`, for 25 seconds. From the file, write into the ledger the `SourceContext` and property names of every line about `/health-status`: the request start and finish, the endpoint lines, and the HTTP client's four lines. Expected: properties `Path` or `RequestPath`, `StatusCode`, `EndpointName`, and a `SourceContext` beginning `System.Net.Http.HttpClient.`. If the names differ, the tests in step 2 use the names found; ledger a ruling.

- [ ] **Step 2: Write the failing tests** in `HealthQuestionsTests.cs`, building `LogEvent`s with the captured property names:

  - `The_sites_own_health_question_is_routine`: Information events with `RequestPath = "/health-status"`; with `Path = "/health-status"`; with `EndpointName = "Health checks"`; with the captured HTTP-client `SourceContext` and a `Uri` ending `/health-status` → `IsRoutine` is true for each.
  - `A_health_answer_that_failed_is_not_routine`: same events with `StatusCode = 503`, and one at `Warning` level → false.
  - `Other_requests_are_not_routine`: `RequestPath = "/api/app/wells"`, `"/app/health-status-report"`, `"/"`; an HTTP-client event whose `Uri` is another address; an event with no properties → false.
  - `Case_does_not_matter`: `RequestPath = "/Health-Status"` → true.
  - `Outside_development_routine_lines_are_not_kept_and_everything_else_is`: `Quieten(new LoggerConfiguration().WriteTo.Sink(collector), "Production")` → write one routine and one ordinary event → only the ordinary one collected.
  - `In_development_everything_is_kept`: same with `"Development"` → both collected.

- [ ] **Step 3: Run** `dotnet test test/WellheadDynamics.WellStrap.HttpApi.Host.Tests --filter HealthQuestions`. Expected: does not compile (`HealthQuestions` missing).

- [ ] **Step 4: Implement `HealthQuestions`.** `IsRoutine`: false when level ≥ Warning; false when a `StatusCode` property is ≥ 400; otherwise true when `RequestPath` or `Path` equals `Path` ignoring case, or `EndpointName` is `"Health checks"`, or `SourceContext` starts with `System.Net.Http.HttpClient.` and a `Uri` (or `RequestUri`) property's path equals `Path`. `Quieten`: returns the configuration unchanged for `Development`, else `.Filter.ByExcluding(IsRoutine)`.

- [ ] **Step 5: Run the tests.** Expected: PASS.

- [ ] **Step 6: Use it** in `Program.cs`: inside the `UseSerilog` callback, `HealthQuestions.Quieten(loggerConfiguration, context.HostingEnvironment.EnvironmentName)` before the `ReadFrom` calls.

- [ ] **Step 7: Check by hand.** Run as in step 1 for 25 seconds. Expected: `Logs/logs-*.txt` has no Information line naming `/health-status`; with no database the failing health answers (status ≥ 400 or Error) are still there. Run the whole host test project. Expected: PASS.

- [ ] **Step 8: Commit** `Outside development the daily log no longer keeps the site's own health question`.

### Task 2: The upgrade script and housekeeping

**Files:**
- Create: `etc/scripts/upgrade-hosted-database.ps1`
- Modify: `src/WellheadDynamics.WellStrap.HttpApi.Host/web.config` (`stdoutLogEnabled="false"`)
- Delete: `react/yarn.lock`
- Modify: `.gitignore` if `scripts/` output needs ignoring (it should not: the temporary folder is outside the repository)

- [ ] **Step 1: Write the script.** Parameters: `[string]$SettingsFile = "src/WellheadDynamics.WellStrap.HttpApi.Host/appsettings.Production.json"`. Behaviour, in order:
  1. `$ErrorActionPreference = 'Stop'`. Resolve the repository root from `$PSScriptRoot`.
  2. If the settings file does not exist: write `The settings file was not found: <path>. Give its place with -SettingsFile.` and exit 2.
  3. If `dotnet` is not found: write `The .NET SDK was not found. Install it, then run this again.` and exit 2.
  4. Make a new folder under `[IO.Path]::GetTempPath()` named `wellstrap-upgrade-<guid>`.
  5. In `try`: `dotnet publish src/WellheadDynamics.WellStrap.DbMigrator -c Release -o <folder> --nologo`; stop if it fails. Copy the settings file there as `appsettings.Production.json`. `Read-Host -AsSecureString "Host administrator password"`. Set `$env:Seed__AdminPassword` from it and `$env:DOTNET_ENVIRONMENT = 'Production'`, run `dotnet WellheadDynamics.WellStrap.DbMigrator.dll` with the folder as working directory, keep its exit code.
  6. In `finally`: remove `Seed__AdminPassword` and restore `DOTNET_ENVIRONMENT` in the shell's environment; remove the folder.
  7. Write `The hosted database is up to date.` and exit 0, or `The upgrade command stopped with an error (see above). Nothing was left behind.` and exit with the command's code.
  A comment block at the top says what it does and that it was written for Windows PowerShell 5.1 and later.

- [ ] **Step 2: Read it through** against the Review Focus lines (clean-up on failure, password not left in the environment, nothing echoed). There is no PowerShell here to run it; ledger `Task 2: script unproved from the build side`.

- [ ] **Step 3: `web.config`** `stdoutLogEnabled="false"`. Delete `react/yarn.lock`. Run `npm ci --prefix react` is not needed; run `git status` to confirm only these changed.

- [ ] **Step 4: Commit** `A script that runs the upgrade command against the hosted database; start-up log off again; unused lock file removed`.

### Task 3: The guide

**Files:**
- Create: `docs/operations/deploying-to-shared-hosting.md`
- Modify: `README.md` (link), `docs/operations/production-settings.md` (link; "the deployment guide covers them" now points somewhere), `docs/operations/readiness-review.md` (gap 6 closed as far as a guide goes), `docs/superpowers/specs/2026-12-07-wellstrap-design.md` (stage table row), `website/README.md` only if it mentions deployment of the product (it does not: leave).

- [ ] **Step 1: Write the guide** with the eleven sections of the spec's section 5, 5.1's tenant addresses, and the "when it goes wrong" table holding every row of the spec's section 3 with the exact words of each message as the site writes them now (copy them from the code: `SignInCertificate`, `ProductionSettings`, `CookieKeys`, `SignInAddressAtStartup`). Head note: not yet followed start to finish on a fresh account. Example settings file with placeholders. The quick-reference for turning the start-up log on for a day. Last section, marked as particular to one kind of control panel.

- [ ] **Step 2: Check it against the code.** Every setting name in the guide exists in `ProductionSettings` or is read by the host (`grep` each). Every quoted message is found in the source. Every file path exists. Expected: no misses; fix the guide where there are.

- [ ] **Step 3: Links and records.** README, settings guide, readiness review, stage table.

- [ ] **Step 4: Commit** `Stage 28: the guide to putting the site on shared Windows hosting`.

### Task 4: Whole-branch check

- [ ] **Step 1:** `dotnet test` (whole suite, alone, in the background; no edits while it runs). Expected: all six projects pass.
- [ ] **Step 2:** `npm test --prefix react -- --run` is not needed (no app change); confirm with `git diff --stat origin/main -- react` showing only the lock file's removal, and that `react/package-lock.json` is untouched.
- [ ] **Step 3:** Self-review of the whole branch against the spec and the Review Focus. Report rulings and deferred minors. Ask before pushing.

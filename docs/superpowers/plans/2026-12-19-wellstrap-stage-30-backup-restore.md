# Stage 30: Backup and Restore Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A guide to backing up and restoring WellStrap's databases, a `--check` mode of the upgrade command that proves a restore, and a rehearsal script.

**Architecture:** The check is a Domain service beside the upgrade service, walking the same tenant list. What a database's schema state is sits behind a small interface, implemented with EF Core for real and from the model in the tenancy tests (SQL Server migrations do not run on SQLite). The command line is parsed by a small Domain class so it can be tested.

**Tech Stack:** ABP 11.0.1, EF Core, .NET 11, xUnit + Shouldly, PowerShell 5.1 scripts (not runnable in the workspace).

**Spec:** `docs/superpowers/specs/2026-12-19-wellstrap-stage-30-backup-restore-design.md`

## Global Constraints

- The check never changes a database: no migration, no seed, no file or database created.
- No connection string, server name, login, password or passphrase in output or log. Errors go through `ConnectionStringMasker.Mask` as the upgrade's do.
- The old system is "research data" only; nothing from it enters the repository.
- No real agency, form, state or equipment maker named. The host is "the shared host".
- No screens, so no mockups.
- Scripts written for Windows PowerShell 5.1; they cannot be run here and the report says so.
- Ask before pushing or opening a pull request.

## Review Focus

1. A tenant row whose stored connection string has no `enc:` prefix (stored plain): the check opens it and does not call that a passphrase failure.
2. A database that exists but is empty (restore made the database, not its tables): FAIL with a sentence, not an exception trace.
3. Two tenants sharing one dedicated database: each gets its own line.
4. `--check` given twice, or with a settings argument such as `--ConnectionStrings:Default=...`: still a check; a settings argument is not "unknown".
5. Central database unreachable: one FAIL line for Host, no tenant lines, exit 1, and nothing created.

---

### Task 1: The check service

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Domain/Data/IWellStrapDbSchemaChecker.cs`, `src/WellheadDynamics.WellStrap.Domain/Data/CheckReport.cs`, `src/WellheadDynamics.WellStrap.Domain/Data/WellStrapDbCheckService.cs`
- Modify: `src/WellheadDynamics.WellStrap.Domain/Data/NullWellStrapDbSchemaMigrator.cs` neighbour: add `NullWellStrapDbSchemaChecker.cs`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/DatabaseCheckTests.cs`, `TestSchemaChecker.cs`, registration in `WellStrapTenancyTestModule.cs`

**Interfaces:**
- Produces:
  - `record SchemaState(bool Exists, bool HasTables, int Pending, int Unknown)`
  - `interface IWellStrapDbSchemaChecker { Task<SchemaState> CheckAsync(); }` (answers for the database the current tenant resolves to; must not create it)
  - `class CheckReport { IReadOnlyList<MigrationResult> Results; bool HasFailures; int SharedTenants; IReadOnlyList<string> BackUp; }`
  - `class WellStrapDbCheckService : ITransientDependency { Task<CheckReport> CheckAsync(); }`
  - Sentences (exact): `"The database does not exist or cannot be opened."`, `"The database is empty: it has none of WellStrap's tables."`, `"Its connection string could not be read with this encryption passphrase."`, `"{n} schema change(s) have not been applied. Run the upgrade."` (`1 schema change has`), `"It was made by a newer version of WellStrap than this command."`

- [ ] **Step 1: Write the failing tests** in `DatabaseCheckTests : WellStrapTenancyTestBase`
  - `Everything_whole_is_all_OK_and_lists_what_to_back_up`: two dedicated (`chk-a`, `chk-b`), two shared → Results `Host, chk-a, chk-b` in that order all succeeded; `SharedTenants == 2`; `BackUp` is `Host, chk-a, chk-b`.
  - `A_connection_string_from_another_passphrase_fails_that_tenant_only`: overwrite one tenant's stored value with `"enc:" + "not-base64-of-anything"` → that line fails with the passphrase sentence; the other tenant OK.
  - `A_connection_string_stored_plain_is_opened_as_it_is`.
  - `A_tenant_database_that_is_gone_fails_and_is_not_created`: delete the tenant's SQLite file → FAIL with the does-not-exist sentence; `File.Exists` still false after.
  - `An_empty_database_fails_with_its_sentence`: replace the file with an empty one.
  - `Pending_changes_fail_with_the_count` and `A_newer_database_says_so` (through `TestSchemaChecker` faults).
  - `Host_unreachable_stops_before_any_tenant`.
  - `Nothing_is_written`: user count in host and tenant files the same before and after; file modification times unchanged.
  - `No_connection_string_is_in_any_line`: no result's `Error` contains `Data Source`.
  - `Two_tenants_on_one_database_each_get_a_line`.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.Tenancy.Tests --filter DatabaseCheck` — Expected: does not compile (types missing).
- [ ] **Step 3: Implement.** Host first (`_currentTenant.Change(null)`); on host failure return. Tenants in name order; for a tenant with connection strings: `ConnectionStringProtector.Unprotect` in a try (any exception → passphrase sentence), then under `_currentTenant.Change(tenant.Id)` ask the checker; map `SchemaState` to the first failing sentence; any other exception → masked message as `Describe` does. `TestSchemaChecker`: `IRelationalDatabaseCreator.ExistsAsync`/`HasTablesAsync` on the resolved context, plus `TestCheckFaults { Dictionary<string,(int Pending,int Unknown)> }` keyed by database file name.
- [ ] **Step 4: Run** the same filter — Expected: all pass. Then `--filter "MigrationReport|EveryServiceMethod"` — pass.
- [ ] **Step 5: Commit** `Stage 30: a check of every database that changes nothing`

### Task 2: The real schema checker

**Files:**
- Create: `src/WellheadDynamics.WellStrap.EntityFrameworkCore/EntityFrameworkCore/EntityFrameworkCoreWellStrapDbSchemaChecker.cs`
- Test: `test/WellheadDynamics.WellStrap.EntityFrameworkCore.Tests/EntityFrameworkCore/SchemaCheckerTests.cs`

**Interfaces:**
- Consumes: `IWellStrapDbSchemaChecker`, `SchemaState`.
- Produces: `static Task<SchemaState> EntityFrameworkCoreWellStrapDbSchemaChecker.StateOfAsync(DbContext context)` used by the instance method with the resolved `WellStrapDbContext`.

- [ ] **Step 1: Failing tests**, each on its own temporary SQLite file with a `WellStrapDbContext` built directly:
  - no file → `Exists false`, and the file still does not exist;
  - empty file → `Exists true, HasTables false`;
  - tables created, no history → `Pending == number of migrations in the assembly`, `Unknown 0`;
  - history holding every known migration → `Pending 0, Unknown 0`;
  - history with one more row `99991231000000_FromLater` → `Unknown 1`.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.EntityFrameworkCore.Tests --filter SchemaChecker` — Expected: does not compile.
- [ ] **Step 3: Implement** with `IRelationalDatabaseCreator.ExistsAsync`, `HasTablesAsync`, `Database.GetMigrations()`, `GetAppliedMigrationsAsync()`. Never call `CanConnect`/`Open` before `ExistsAsync` (opening a missing SQLite file creates it).
- [ ] **Step 4: Run** — Expected: pass; whole EF test project passes.
- [ ] **Step 5: Commit** `Stage 30: schema state read through EF Core`

### Task 3: `--check` on the command

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Domain/Data/UpgradeCommandLine.cs`
- Modify: `src/WellheadDynamics.WellStrap.Domain/Settings/ProductionSettings.cs` (`SettingsFor.CheckCommand`: as the upgrade command but `Seed:AdminPassword` not required; program name "The check"), `src/WellheadDynamics.WellStrap.DbMigrator/DbMigratorHostedService.cs`, `Program.cs`
- Test: `test/WellheadDynamics.WellStrap.Domain.Tests/Data/UpgradeCommandLineTests.cs`, additions to `Settings/ProductionSettingsTests.cs`

**Interfaces:**
- Produces: `enum UpgradeCommandMode { Upgrade, Check, Refused }`; `record UpgradeCommandLine(UpgradeCommandMode Mode, string? Refusal)`; `static UpgradeCommandLine Parse(string[] args)`. `--check` (any case, once or more) → Check. An argument containing `=` or starting `--` followed by a name containing `:` , and the value after it, is a setting and passes. Anything else → Refused with `"'{arg}' is not something this command knows. Use --check to check without changing anything, or no argument to upgrade."`
- Output lines after the results in check mode: `Shared tenants (in Host): {n}` and `Back up: {names, comma separated}`. Exit code 2 for Refused, before any database is opened.

- [ ] **Step 1: Failing tests**: no args → Upgrade; `--check` → Check; `--CHECK --check` → Check; `--chekc` → Refused naming it; `check` → Refused; `--ConnectionStrings:Default=x --check` → Check; `--ConnectionStrings:Default x` → Upgrade; `Seed__AdminPassword=x` → Upgrade. `ProductionSettings.Problems(..., SettingsFor.CheckCommand)` in Production without `Seed:AdminPassword` → no problem about it; with the repository passphrase → still refused.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.Domain.Tests --filter "UpgradeCommandLine|ProductionSettings"` — Expected: does not compile.
- [ ] **Step 3: Implement**; hosted service takes the parsed line (registered in `Program.cs` as a singleton), refuses first, then picks settings rule and service by mode. Check mode does not call `AddInitialMigrationIfNotExist`.
- [ ] **Step 4: Run** the filter — pass. By hand: `dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator -- --chekc` → the sentence, exit code 2; `DOTNET_ENVIRONMENT=Production ... -- --check` with no secrets → refused naming settings, not naming `Seed:AdminPassword`; `-- --check` in development with no SQL Server → `FAIL Host: ...`, exit 1, password masked.
- [ ] **Step 5: Commit** `Stage 30: the upgrade command checks with --check`

### Task 4: Scripts

**Files:**
- Modify: `etc/scripts/upgrade-hosted-database.ps1` (`-Check` switch: no password question, runs with `--check`)
- Create: `etc/scripts/rehearse-restore.ps1` (parameters `-Server` default `localhost`, `-Central` database name, `-Tenant` database name; design section 6)

- [ ] **Step 1:** Write both. The rehearsal uses `Invoke-Sqlcmd` if present, else `sqlcmd`, with Windows sign-in only (no password handled); every `DROP` and `RESTORE` names a database ending `_Rehearsal`, checked in code before the statement is sent; refuses if either `_Rehearsal` database exists; `finally` drops the copies and deletes the files.
- [ ] **Step 2:** Read each script through once against the design; grep that no statement can name a database without the ending. Expected: `grep -n "DROP\|RESTORE" etc/scripts/rehearse-restore.ps1` shows only lines built from the `_Rehearsal` names.
- [ ] **Step 3: Commit** `Stage 30: check switch on the hosted script; a restore rehearsal` — ledger notes neither script was run.

### Task 5: The guide

**Files:**
- Create: `docs/operations/backup-and-restore.md` (design section 5, ten parts)
- Modify: `docs/operations/readiness-review.md` (gap 5 closed as far as it is; stage note), `deploying-to-shared-hosting.md` (backup line and "not covered" list point to the guide), `database-upgrade.md` (a "Checking without changing" section), `first-run.md` backup line, the stage table (row 30), `README.md` operations list if it has one

- [ ] **Step 1:** Write. "What was rehearsed" says: the check is tested on SQLite; the real schema reading is tested on SQLite files; nothing was run on SQL Server; the rehearsal script and the host's buttons have not been tried.
- [ ] **Step 2:** `grep -rn -i "TRData" docs src etc` → nothing; no host or agency named beyond what the hosting guide already says.
- [ ] **Step 3:** Full `dotnet test` (about 33 minutes, nothing edited while it runs). Expected: six `Passed!` lines.
- [ ] **Step 4: Commit** `Stage 30: backup and restore guide`

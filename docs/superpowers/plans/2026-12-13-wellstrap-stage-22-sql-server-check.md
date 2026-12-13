# Stage 22: a SQL Server check the owner can run Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task, inline. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** One `dotnet test` project that, when given a connection string to a database that does not exist, proves the migrations (stage 20's data move included) on SQL Server, measures the stage 18 slow case there, writes a result file and removes the database.

**Architecture:** A new test project, `WellheadDynamics.WellStrap.SqlServer.Check`, references the Tenancy test project and reuses its harness. The Tenancy test module learns one switch, `TestDatabaseMode`, that points it at SQL Server instead of SQLite files; only the new assembly ever sets it. The check is one ordered run (`SqlServerCheck.RunAsync`) driven by a single fact that is skipped unless `WELLSTRAP_SQLSERVER_CHECK` is set. Everything that does not need SQL Server is a plain class with tests that always run.

**Tech Stack:** xUnit, ABP test harness, EF Core migrations (`IMigrator`), `Microsoft.EntityFrameworkCore.SqlServer`.

**Spec:** `docs/superpowers/specs/2026-12-13-wellstrap-stage-22-sql-server-check-design.md`

## Global Constraints

- No product code changes. Only `test/` and `docs/`.
- The check runs host-side in the one scratch database: no tenant is created, so no part of the tenant-provisioning harness is exercised on SQL Server.
- Environment variables: `WELLSTRAP_SQLSERVER_CHECK` (the owner's connection string); `WELLSTRAP_CHECK_ON_SQLITE=1` (the builder's switch: run the provider-neutral steps on SQLite); `WELLSTRAP_CHECK_WELLS` (optional size, default 30000).
- The connection string, server and login never appear in the result file or in any assertion message.
- The database is dropped only if this run created it, and always then.
- Existing suites are unaffected: with no variable set the new project reports its SQL Server fact as skipped, and `TestDatabaseMode` is at its default everywhere else.
- Full `dotnet test` runs alone with no edits meanwhile.

## Review Focus

1. The named database already exists: nothing is migrated, written or dropped.
2. A step throws half way: later steps are marked "not run", the file is still written, the database is still dropped.
3. The database name contains characters that need quoting: it is never spliced into SQL by hand (creation and removal go through the library).
4. `WELLSTRAP_CHECK_WELLS` is not a number or is tiny: the default is used, with a line in the file saying so.
5. A measurement of zero rows (the scope asked again): it is recorded, not treated as a failure.

---

### Task 1: The project, the switch and the parts that need no database

**Files:**
- Create: `test/WellheadDynamics.WellStrap.SqlServer.Check/` (`.csproj`, `CheckSettings.cs`, `CheckResult.cs`, `SqlServerFactAttribute.cs`, `CheckPartsTests.cs`), `test/WellheadDynamics.WellStrap.Tenancy.Tests/TestDatabaseMode.cs`
- Modify: `WellStrapTenancyTestModule.cs`, `WellheadDynamics.WellStrap.slnx`

**Interfaces:**
- Produces:
  - `static class TestDatabaseMode { static string? SqlServerConnectionString { get; set; } }`. When set, the module uses it as the default connection, `UseSqlServer()`, and skips creating tables (the schema comes from migrations).
  - `record CheckSettings(string? ConnectionString, bool OnSqlite, int Wells, string? SizeNote) { static CheckSettings Read(Func<string, string?> env); string DatabaseName; }`
  - `class CheckResult { void Passed(string step, string? detail = null); void Failed(string step, Exception why); void NotRun(string step); void Measure(string what, TimeSpan time, long reads); void Index(string name, long seeks, long scans); string Write(string directory); string Text(CheckSettings settings); bool AllPassed; }`. `Text` and failure reasons replace any occurrence of the connection string with "(connection string)".
  - `SqlServerFactAttribute : FactAttribute` — sets `Skip` unless one of the two variables is set.

- [ ] **Step 1:** Failing tests in `CheckPartsTests`: settings from the variables (unset; set; size not a number → 30000 with a note; size below 200 → 30000 with a note; database name read from the string); the result text has the designed sections, lists steps in the order recorded, shows a measurement with zero reads, and never contains the connection string even when an exception message does; after a failure `NotRun` steps are listed as "not run"; `SqlServerFactAttribute` skips when neither variable is set.
- [ ] **Step 2:** Run `dotnet test test/WellheadDynamics.WellStrap.SqlServer.Check`. Expected: FAIL (types missing).
- [ ] **Step 3:** Implement; add the project to the solution.
- [ ] **Step 4:** Run it: PASS, with the SQL Server fact skipped. Run `t $TEN --filter "Harness|TenantStore"`: PASS (the switch at its default changes nothing).
- [ ] **Step 5:** Commit `test: a SQL Server check project, skipped unless told where the server is`.

### Task 2: The large tenant and the measurements (provider-neutral, proved on SQLite)

**Files:**
- Create: `SqlServer.Check/LargeTenant.cs`, `SqlServer.Check/Measurements.cs`, `SqlServer.Check/TheCheck.cs` (the test class, deriving from the Tenancy harness's `AccessTestBase`)
- Test: `TheCheck.The_whole_check` under `WELLSTRAP_CHECK_ON_SQLITE=1`

**Interfaces:**
- Produces:
  - `LargeTenant.BuildAsync(harness, int wells)` → `(Guid RouteId, Guid LeaseOfMostId, int OnRoute, int OnLeaseOfMost)`: wells, wellbores, completions and three history rows each, inserted through repositories in batches of 1,000; 40 completions in force on the route; all but 25 wells on one lease.
  - `Measurements.TakeAsync(harness, tenant facts, CheckResult)` records, for the route user and for the lease-of-most user: the scope, the scope asked again in the same unit of work, the first page of the well list, and the well list report.

- [ ] **Step 1:** Write `The_whole_check` so that in SQLite mode it runs "large tenant" and "measure" and writes the file, asserting the file exists, has eight measurements, and that the route user's scope read fewer than 400 rows and saw exactly 40 wells.
- [ ] **Step 2:** Run with `WELLSTRAP_CHECK_ON_SQLITE=1 WELLSTRAP_CHECK_WELLS=2000`. Expected: FAIL (classes missing).
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run again at 2,000 wells, then once at the default 30,000 to see the time it takes here; record both in the ledger. Expected: PASS.
- [ ] **Step 5:** Commit `test: the large tenant and its measurements, through the product's own code`.

### Task 3: The SQL Server steps, the guide, and the whole-suite checks

**Files:**
- Create: `SqlServer.Check/ScratchDatabase.cs`, `SqlServer.Check/UpgradeSteps.cs`, `SqlServer.Check/IndexUse.cs`
- Modify: `TheCheck.cs`, `docs/operations/first-run.md`, the stage 22 design ("11. As built"), the parent design (stage row; open items)

**Interfaces:**
- Produces:
  - `ScratchDatabase { static Task<bool> ExistsAsync(string cs); Task MigrateToAsync(string? migration); Task DropAsync(); static string Before(IEnumerable<string> all, string name) }` over a bare `WellStrapDbContext` with `UseSqlServer`; exists/create/drop go through `IRelationalDatabaseCreator` and `IMigrator`, never hand-built SQL.
  - `UpgradeSteps.SeedOldShapeAsync(harness)` → three completions (all three interests, one, none), inserted through repositories, their old columns set with one parameterised `UPDATE` each; `UpgradeSteps.VerifyAsync(harness, seeded)`.
  - `IndexUse.ReadAsync(db)` → per index on `WsCompletionAssignments`: seeks and scans from `sys.dm_db_index_usage_stats`, read before and after the scope and subtracted.
  - Order in `The_whole_check` (SQL Server mode): refuse-or-go → migrate to before `DatedInterests` → start the harness → old-shape data → migrate to the end → verify the move → no pending model changes → large tenant → index counts before → measure → index counts after → write → drop (in a `finally`).

- [ ] **Step 1:** Failing tests that need no server: `ScratchDatabase.Before` picks the migration before a named one and throws a clear error if the name is not found; the step runner marks every step after a failure "not run" and still calls the clean-up (Review Focus 2), tested with stand-in steps.
- [ ] **Step 2:** Run: FAIL. Implement. Run: PASS.
- [ ] **Step 3:** Build the project and read `The_whole_check`'s SQL Server path once more against the design, line by line: it cannot be run here.
- [ ] **Step 4:** Guide section "Checking on SQL Server"; "11. As built" naming exactly which steps have and have not been run; parent design.
- [ ] **Step 5:** `dotnet test` alone (the new project's fact is skipped); `has-pending-model-changes`. Self-review; ledger.
- [ ] **Step 6:** Commit `test: the SQL Server steps of the check, and how to run it`.

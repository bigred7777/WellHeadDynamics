# Stage 38: Tenant Export and Removal — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task, inline. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A tenant's data can be downloaded as a .zip of spreadsheets, by the host side or the tenant's administrator, and a deactivated tenant can be removed for good by the host side.

**Architecture:** One class in the database project reads the database model and sorts every table into: a tenant's own, a tenant's by way of a parent record, the host's, or left out of the export. Export and removal both go through it, behind an interface the application layer uses. The export writes one workbook per subject into a zip with the workbook library already in use. Removal runs delete statements chosen by the tenant's id, children before parents, in a transaction.

**Tech Stack:** ABP 11 / .NET 11, EF Core model metadata, ClosedXML (already referenced), `System.IO.Compression`, React 19 + TanStack Query, xUnit + Shouldly, Vitest + msw.

**Spec:** `docs/superpowers/specs/2026-12-30-wellstrap-stage-38-tenant-export-removal-design.md`

## Global Constraints

- The export never holds a password hash, a security stamp, a sign-in token, or a message between two people.
- Rows are chosen by the tenant's id and nothing else.
- Removal is refused unless the tenant is inactive and the name sent matches exactly (same letters, same case).
- A shared tenant is removed in one transaction: a failure removes nothing.
- No table is handled by a hand-kept list of names except the three short lists the guard checks: left out of the export, the host's own, and reached through a parent.
- New tenant-side permission `WellStrap.DataExport` ("Download all data"); no starter role holds it. Host side needs `WellStrap.Tenants.Manage`.
- The zip is `<tenant>-export-<yyyy-MM-dd>.zip`; a sheet holds at most 1,048,575 rows of data and continues as "Name (2)".
- Error codes `WellStrap:TenantData:<Rule>` with sentences in `en.json`.
- No real agency, form, state or equipment maker is named. The old system is "research data" and nothing from it enters the repository.
- Tests first; a test that passes on first run is confirmed by breaking the code on purpose, or reported as not seen failing.
- Test filters use `FullyQualifiedName~`. No edits while the full suite runs.

## Review Focus

1. **Another tenant's rows**: after removing one of two tenants that both have data in every table, every row of the other must still be there, and the export of one must hold nothing of the other. (Tasks 2, 4)
2. **A secret in the file**: the zip, unpacked and searched as text, must not hold a password hash, a security stamp, a token, or a private message. (Task 2)
3. **A table nobody decided about**: a table in the model that is in none of the lists and has no tenant id must fail the guard with words that say what to decide. (Task 1)
4. **The wrong tenant**: the name check on the server, an active tenant, and an id that is not there. (Task 4)
5. **Half removed**: a failure partway through a shared tenant's removal leaves every row; a dedicated tenant whose database cannot be reached is not half-removed without the explicit second choice. (Task 4)

---

### Task 1: What belongs to a tenant

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Domain/TenantData/ITenantTables.cs`, `TenantTable.cs`
- Create: `src/WellheadDynamics.WellStrap.EntityFrameworkCore/TenantData/TenantTables.cs`, `TenantTableLists.cs`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/TenantData/TenantTablesTests.cs`

**Interfaces:**
- Produces:
  - `enum TenantTableKind { Own, ThroughParent, Host }`
  - `record TenantTable(string Name, TenantTableKind Kind, string Workbook, string Sheet, bool InExport, string? LeftOutBecause, string? ParentTable, string? ParentKeyColumn, IReadOnlyList<string> Columns, IReadOnlyList<string> SecretColumns)`
  - `ITenantTables.All : IReadOnlyList<TenantTable>` (every table of the model) and `ITenantTables.InRemovalOrder : IReadOnlyList<TenantTable>` (the tenant's tables, each before any table it points at).
  - `TenantTableLists`: `LeftOut` (table → reason), `HostOwn` (table → reason), `ThroughParent` (table → parent table and key column), `SecretColumns` (table → columns never exported), `Workbooks` (table-name prefix or name → workbook; anything unplaced goes to "Other").

- [ ] **Step 1: Write the failing tests:**
  - **the guard**: every table of the model is exactly one of: has a tenant id; in `HostOwn`; in `ThroughParent`. A table that is none fails with "… decide whether it belongs to a tenant" naming it; a table in two fails; a name in a list that is not a table fails (a list gone stale);
  - every tenant table is either in the export or in `LeftOut` with a reason of at least ten letters; the two message tables of stage 36 and the sign-in token tables are left out;
  - the users table's password hash and security stamp, and any column whose name ends in "Hash", "Stamp", "Secret" or "Token", are in `SecretColumns` or the test fails naming the column;
  - the three support tables are the host's own; the tenant list and its connection strings are the host's own;
  - `InRemovalOrder` puts every table before each table its foreign keys point at (checked against the model for all of them), and holds every tenant table once;
  - sheet names are unique within a workbook, at most 31 letters, with none of the characters a sheet name cannot have; nothing lands in "Other".
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.Tenancy.Tests --filter "FullyQualifiedName~TenantTables"`. Expected: does not compile.
- [ ] **Step 3: Implement.** The lists are filled by running the guard and deciding each table it names; every decision gets its reason in words.
- [ ] **Step 4: Run.** Expected: pass. Break one list entry on purpose to see the guard's words.
- [ ] **Step 5: Commit** "Stage 38: every table is known to be a tenant's, the host's, or left out".

### Task 2: The export

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Domain/TenantData/ITenantDataReader.cs`
- Create: `src/WellheadDynamics.WellStrap.EntityFrameworkCore/TenantData/TenantDataReader.cs`
- Create: `src/WellheadDynamics.WellStrap.Application/TenantData/TenantExportWriter.cs`, `TenantExportReadMe.cs`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/TenantData/TenantExportTests.cs`, `EveryTableFilled.cs` (test helper)

**Interfaces:**
- Consumes: `ITenantTables`.
- Produces:
  - `ITenantDataReader.ReadAsync(Guid tenantId, TenantTable table, Func<IReadOnlyList<object?>, Task> row) : Task<long>` (rows of that tenant only, in a stable order, secret columns never read; the support tables are read from the host database by the tenant's id);
  - `TenantExportWriter.WriteAsync(Guid tenantId, string tenantName, Stream zip) : Task<TenantExportSummary>`; `TenantExportSummary { Rows, Tables, FileName }`;
  - `EveryTableFilled.InAsync(tenant)`: demo data plus whatever else is needed for at least one row in every tenant table; a test asserts it leaves none empty.

- [ ] **Step 1: Write the failing tests:** for a tenant with a row in every table: the zip holds `Read me.txt` and the workbooks; every exported table has a sheet whose row count equals the table's rows for that tenant and whose headings are its columns less the secret ones; no sheet exists for a left-out table; **the unpacked text of every file holds none of**: the users' password hashes and security stamps (read from the database and searched for), the text of a private message, the text of another tenant's well name; a date column is a date cell and a number a number cell; an empty tenant gives headings and no rows; a dedicated tenant's export reads its own database and the support sheets come from the host's; with the sheet limit lowered for the test to 5, a table of 12 rows is on three sheets ("X", "X (2)", "X (3)") each with headings; the Read me names the organization, the date, each workbook, and each left-out table with its reason.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~TenantExport"`. Expected: does not compile.
- [ ] **Step 3: Implement.** Rows are read with a data reader and written as they come, one table at a time, so a table is never held whole in memory by this code.
- [ ] **Step 4: Run.** Expected: pass. **Step 5: Commit** "Stage 38: a tenant's data as a zip of spreadsheets".

### Task 3: Taking an export

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Application.Contracts/TenantData/ITenantDataAppService.cs`, `TenantDataDtos.cs`
- Create: `src/WellheadDynamics.WellStrap.Application/TenantData/TenantDataAppService.cs`
- Modify: `WellStrapPermissions.cs`, `WellStrapPermissionDefinitionProvider.cs`, `WellStrapDomainErrorCodes.cs`, `en.json`, `ApiRoutesTests.cs`, `EveryServiceMethodTests.cs`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/TenantData/TenantDataAppServiceTests.cs`

**Interfaces:**
- Produces:
  - `WellStrapPermissions.DataExport = "WellStrap.DataExport"` (tenant side)
  - `ITenantDataAppService.DownloadMineAsync() : IRemoteStreamContent` (tenant side, needs `DataExport`, refused for a limited person with `WellStrap:TenantData:Limited`)
  - `ITenantDataAppService.DownloadAsync(Guid tenantId) : IRemoteStreamContent` (host side, needs `Tenants.Manage`)
  - Routes `GET /api/app/tenant-data/download-mine`, `GET /api/app/tenant-data/{tenantId}/download` (as the framework names them; the route test's list follows the framework).

- [ ] **Step 1: Write the failing tests:** the tenant's own download is its data, named `<tenant>-export-<today by the tenant's clock>.zip`; without the permission it is refused; a limited person is refused with the sentence; called on the host side it is refused; the host download gives the named tenant's data for an active and an inactive tenant; called from inside a tenant it is refused (even for that tenant); an unknown tenant is not found; the permission is tenant-side and no starter role holds it while the administrator role does; each download writes one log line with who, which tenant and how many rows.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~TenantDataAppService"`. Expected: does not compile.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run**, pin the routes, add the service to the guard (open: takes a tenant's id on the host side only). Expected: pass.
- [ ] **Step 5: Commit** "Stage 38: the host and a tenant's administrator can take an export".

### Task 4: Removing a tenant

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Domain/TenantData/ITenantDataRemover.cs`
- Create: `src/WellheadDynamics.WellStrap.EntityFrameworkCore/TenantData/TenantDataRemover.cs`
- Modify: `ITenantAdminAppService.cs`, `TenantAdminAppService.cs`, DTOs, `ApiRoutesTests.cs`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/TenantData/TenantRemovalTests.cs`

**Interfaces:**
- Consumes: `ITenantTables.InRemovalOrder`, `EveryTableFilled`.
- Produces:
  - `ITenantDataRemover.RemoveRowsAsync(Guid tenantId) : Task<RemovedCounts>` (the tenant's rows in the current database, in the caller's transaction) and `RemoveHostRecordsAsync(Guid tenantId) : Task<RemovedCounts>` (support conversations, settings, profile, connection string, the tenant record); `RemovedCounts { Rows, Tables }`;
  - `ITenantAdminAppService.RemoveAsync(Guid id, RemoveTenantDto { Name, DatabaseIsGone }) : TenantRemovedDto { Name, Rows, Tables, DatabaseLeft (null for shared) }`;
  - Codes: `StillActive` "Deactivate the tenant first.", `WrongName` "The name typed does not match this tenant. Nothing was removed.", `DatabaseUnreachable` "Its database could not be reached, so nothing was removed. If the database is gone for good, say so and remove what the host keeps.", `Limited` "Someone limited to certain routes, leases or batteries cannot download all the data."
  - Route `POST /api/app/tenant-admin/{id}/remove`.

- [ ] **Step 1: Write the failing tests:**
  - two shared tenants each with a row in every table: removing one leaves, table by table, none of its rows and exactly the other's count as before; the host's own tables keep everything but that tenant's records; its support conversations are gone from the host and the other's are not;
  - the same with the removed tenant dedicated: its own database has none of its rows, the shared database is untouched but for the host records, and `DatabaseLeft` names the database (not the password);
  - an active tenant: `StillActive`, nothing removed; a wrong name, a name differing only in case, an empty name: `WrongName`, nothing removed; an unknown id: not found; without `Tenants.Manage`: refused; from inside a tenant: refused;
  - a failure partway (a remover that throws after the third table, substituted for the test): for a shared tenant every row is still there and the tenant is still listed. *(The tests run without transactions, so this one runs against a real transaction on its own connection; if that cannot be arranged in the harness it is recorded as not proved and the report says so.)*
  - a dedicated tenant whose database file has been deleted: `DatabaseUnreachable` and the tenant is still listed with its host records; with `DatabaseIsGone` it is removed; `DatabaseIsGone` on a tenant whose database answers is refused (it must not be a way to skip the rows);
  - afterwards a new tenant of the same name can be made and has no wells, no users but its administrator, and no conversations.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~TenantRemoval"`. Expected: does not compile.
- [ ] **Step 3: Implement.** Deletes are `DELETE … WHERE TenantId = @id` per table in removal order; a table reached through a parent is emptied by a delete that names the parent's rows. One log line at the end.
- [ ] **Step 4: Run** this, `TenantAdmin`, and Task 2's filter. Expected: pass.
- [ ] **Step 5: Commit** "Stage 38: a deactivated tenant can be removed for good".

### Task 5: The pages

**Files:**
- Create: `react/src/features/tenants/RemoveTenantDialog.tsx` (+ test), `react/src/features/setup/DownloadDataPage.tsx` (+ test)
- Modify: `react/src/features/tenants/api.ts`, `TenantsPage.tsx` (+ test), `react/src/features/setup/SetupLayout.tsx`, `react/src/routes/router.tsx`, `react/src/test/render.tsx`

**Interfaces:**
- Consumes: the routes of Tasks 3 and 4.
- Produces: route `/setup/download-data`; a download helper that saves the response under the file name the server gives.

- [ ] **Step 1: Write the failing tests:** every row has **Export**, which asks for that tenant's file and saves it under the server's name, and shows a sentence while it is being made and the refusal if it fails; **Remove** shows only for an inactive tenant and only to someone who can manage tenants; the dialog says what goes, offers the export, keeps "Remove for good" off until the name typed matches exactly, and sends the name; a dedicated tenant's dialog says its database will be left; after removing, the row is gone and the page says how many rows from how many tables, and names the database left; `DatabaseUnreachable` shows its sentence and then offers the tick "Its database is gone; remove what the host keeps", which sends `databaseIsGone: true`; any other refusal shows its sentence and removes nothing. **Download our data** is in Setup only with `WellStrap.DataExport`; the page says what is in the file and what is left out, downloads on the button, and shows a refusal.
- [ ] **Step 2: Run** `npx vitest run src/features/tenants src/features/setup`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** those, then `npx vitest run` and `npx tsc -b` (restore `tsconfig.tsbuildinfo`). Expected: pass, clean.
- [ ] **Step 5: Commit** "Stage 38: Export and Remove on Tenants, and Download our data".

### Task 6: How big, guides, a look, and the whole suite

**Files:**
- Modify: `docs/operations/first-run.md` (step 37), `deploying-to-shared-hosting.md`, `readiness-review.md` (row 14)
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/TenantData/TenantExportSizeTests.cs`

- [ ] **Step 1:** Measure: export and removal of the demo tenant, and of a tenant with ten times its daily records (generated the way the large-report test builds its tenant). Record seconds, the zip's size, and the most memory the process held. One test keeps the demo tenant's export under a generous limit so a later stage that makes it much slower is noticed; the numbers themselves go in the report and the hosting guide.
- [ ] **Step 2:** Write the guide parts, with the numbers.
- [ ] **Step 3:** Render Tenants, the dialog and the Setup page to pictures and compare with the mockups; unpack one export and open a workbook's sheets as a reader would.
- [ ] **Step 4:** Self-review of the whole diff against the spec and the Review Focus list; fix what is found, each fix with a test seen failing.
- [ ] **Step 5:** Full `dotnet test` in the background, nothing edited while it runs; web suite.
- [ ] **Step 6:** Commit. Report every ruling, deferred minor and unproved item. Halt and ask before pushing the build and opening the pull request.

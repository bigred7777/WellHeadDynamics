# Stage 35: Import Wells From a Spreadsheet — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task, inline. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Under Setup, a page that takes an Excel file of wells on the site's template, checks it without writing anything, and loads it all at once when every row is good.

**Architecture:** Four small parts in `Application/Importing`: a reader (workbook to rows of text by heading), a checker (rows plus what the tenant has, to a verdict per row), a loader (a clean check to wells, through the same app services a person uses), and a template writer. One app service fronts them. One new table records each load. The file is never stored: the page sends it to check and again to load, and the load checks afresh.

**Tech Stack:** ABP 11 / .NET 11, EF Core, ClosedXML (already used for report workbooks), React 19 + TanStack Query, Vitest + msw, xUnit + Shouldly.

**Spec:** `docs/superpowers/specs/2026-12-23-wellstrap-stage-35-import-wells-design.md`

## Global Constraints

- Import only adds. No path in this stage updates or deletes a well, operator, lease, battery or list entry.
- Limits: `.xlsx` only, 5 MB (`WellImportConsts.MaxBytes = 5 * 1024 * 1024`), 2,000 rows of wells (`MaxRows = 2000`).
- Needed columns: Operator, Lease, Well number, Status. Headings compare without regard to case, spaces or punctuation.
- Names match existing ones without regard to case or outer spaces; the existing spelling wins. A lease or battery is known by operator and name together.
- Status, class and lift type must exist. Operators, leases, batteries, fields, routes and foremen are added when new.
- Every length and range is the one `CreateWellDto` and its parts already enforce; a row that the well's own page would refuse is a wrong row with the same sentence where one exists.
- Who: `WellStrap.Setup` and `WellStrap.Wells.Edit`, a tenant, and an account with no access limits.
- Error codes `WellStrap:WellImport:<Rule>` with sentences in `en.json`. Row reasons are plain sentences built by the checker, not codes.
- No real agency, form, state or equipment maker is named. The old system is "research data" and nothing from it enters the repository.
- Tests first; a test that passes on first run is confirmed by breaking the code on purpose, or reported as not seen failing.
- Test filters use `FullyQualifiedName~`. No edits while the full suite runs.

## Review Focus

1. **A file that is not what it claims**: a renamed text file, an empty workbook, a workbook with only headings, a sheet with merged or formula cells. Expected: one sentence, no exception text. (Task 1)
2. **Names differing only in case or spaces** across rows and against what exists: one operator, not two. (Task 2)
3. **The same well twice** where one row has the API number and the other only lease and number. Expected: the later row is wrong. (Task 2)
4. **A load after something changed**: a well of the file added by hand between check and load. Expected: nothing added, the new check returned. (Task 4)
5. **A limited or under-permissioned account** calling check, load or template directly. Expected: refused, each. (Task 5)

---

### Task 1: The reader

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Domain.Shared/Importing/WellImportConsts.cs`
- Create: `src/WellheadDynamics.WellStrap.Application/Importing/SheetReader.cs`
- Modify: `WellStrapDomainErrorCodes.cs`, `en.json`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/Importing/SheetReaderTests.cs`

**Interfaces:**
- Produces:
  - `record SheetRow(int Number, IReadOnlyDictionary<string, string> Cells)`: `Number` is the row's number in the spreadsheet; keys are normalized headings (`SheetReader.Key("Well number") == "wellnumber"`); empty cells are absent.
  - `record Sheet(string Name, IReadOnlyList<string> Headings, IReadOnlyList<SheetRow> Rows)`: `Headings` as written in the file, in order.
  - `static Sheet SheetReader.Read(Stream file, string sheetName, int maxRows)`: throws `BusinessException` `WellStrap:WellImport:NotAWorkbook`, `TooManyRows` (data `Max`), `NoRows`.
  - `static string SheetReader.Key(string heading)`.
  - Dates come back as `yyyy-MM-dd` whether the cell is a spreadsheet date or text; numbers as invariant text; a formula cell gives its value.

- [ ] **Step 1: Write the failing tests.** Workbooks are built in the test with ClosedXML into a `MemoryStream`. Cases: headings in another order and as `" WELL  number "`, `"Well_Number"`; a date cell, `"2026-06-15"` and `"6/15/2026"` all read `2026-06-15` in a column whose key ends in `date` or is `statussince`, and stay as typed elsewhere; number cell `8450` reads `"8450"`, `31.9001` reads `"31.9001"`; a blank row between two rows is skipped and row numbers stay the spreadsheet's; trailing blank rows are not counted; the sheet named `Wells` is read when it is second; with no such sheet the first is read; random bytes and an empty stream throw `NotAWorkbook`; headings only throws `NoRows`; 2,001 rows throws `TooManyRows` and 2,000 does not; a duplicate heading keeps the first.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.Tenancy.Tests --filter "FullyQualifiedName~SheetReader"`. Expected: does not compile.
- [ ] **Step 3: Implement** `SheetReader` and the consts and codes. Sentences: `NotAWorkbook` "This is not an Excel workbook (.xlsx).", `TooManyRows` "The file has more than {Max} rows of wells. Split it and load each part.", `NoRows` "The file has no rows of wells.", `TooBig` "The file is larger than 5 MB.", `MissingColumn` "The sheet has no column headed {Column}.", `Changed` "Something changed since the file was checked. Nothing was added. Look at the rows below.", `NotYours` "Importing wells needs an account that is not limited to part of the organization.", `TenantOnly` "Wells are imported into an organization. The host side has none."
- [ ] **Step 4: Run** the same filter. Expected: pass.
- [ ] **Step 5: Commit** "Stage 35: read a workbook's rows by heading".

### Task 2: The checker

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Application.Contracts/Importing/WellImportDtos.cs`
- Create: `src/WellheadDynamics.WellStrap.Application/Importing/WellImportColumns.cs`, `ImportWorld.cs`, `WellImportChecker.cs`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/Importing/WellImportCheckerTests.cs`

**Interfaces:**
- Consumes: `Sheet`, `SheetRow`, `SheetReader.Key`.
- Produces:
  - `WellImportColumns.All`: each column's heading, key, whether needed; `WellImportColumns.Example`: the example row's cells.
  - `ImportWorld`: what the tenant has, as plain data: operators (id, name), leases (id, operatorId, name), batteries (id, operatorId, name), statuses, classes, lift types, list entries for Field, Route, Foreman (id, name, active), wells (leaseId, well number, API number). `Task<ImportWorld> ImportWorldLoader.LoadAsync()` reads it from the repositories.
  - `enum ImportRowVerdict { Good = 0, Wrong = 1, AlreadyHere = 2 }`
  - `WellImportCheckDto { SheetName, RowCount, Good, Wrong, AlreadyHere, List<ImportRowDto> Rows, List<ImportNewNamesDto> WouldAdd, List<string> LookAlikes, List<string> IgnoredHeadings }`; `ImportRowDto { Row, Well, Verdict, List<string> Reasons }`; `ImportNewNamesDto { Kind, List<string> Names }` with kinds "Operators", "Leases", "Batteries", "Fields", "Routes", "Foremen" in that order, empty kinds left out.
  - `ReadyWell`: one good row resolved to names and typed values, for the loader.
  - `static WellImportOutcome WellImportChecker.Check(Sheet sheet, ImportWorld world, DateOnly today)` where `WellImportOutcome(WellImportCheckDto Check, IReadOnlyList<ReadyWell> Ready)`. Throws `MissingColumn` (data `Column`) for the first needed heading absent.

- [ ] **Step 1: Write the failing tests** against a hand-built `ImportWorld` (no database), one behaviour each:
  - a full good row is Good, its `Well` reads "Mesa Verde Unit # 7";
  - each needed cell empty: "Operator is missing." and the like; all reasons of a row are given, not only the first;
  - status, class, lift type not known: `Status "Producing oil" is not one of the statuses set up here. See the Lists sheet of the template.`;
  - not a date, not a number, total depth below 0, interests outside 0 to 100, latitude outside -90 to 90, longitude outside -180 to 180, latitude without longitude, each text over its length: each its own sentence naming the column and the value;
  - already here by API number; by lease and well number without regard to case; an AlreadyHere row has the one reason and is not Wrong;
  - the same well twice by API number, by lease and number, and with the API number on only one of them: the later row is Wrong with "The same well is on row N.";
  - a battery named under an operator other than the well's, when that battery exists only under the other: allowed as a new battery under this operator (known by operator and name together);
  - "caprock ridge energy " and "Caprock Ridge Energy" are one operator; when it exists, nothing is to be added and `ReadyWell` carries the existing spelling;
  - `WouldAdd` lists each new name once, in file order, only from Good rows; leases as "Lease (Operator)" when the same lease name is new under two operators;
  - look-alikes: a new name one insertion, deletion or substitution from an existing or other new name of the same kind, compared without case, gives `"Juniper Partner" is one letter from "Juniper Partners". If they are the same operator, correct the file.`; names of two letters or fewer are never compared;
  - the example row exactly as `WellImportColumns.Example` is skipped and not counted; changed in any cell it is a row like any other;
  - unknown headings are listed in `IgnoredHeadings` as written; a missing needed heading throws `MissingColumn`;
  - "Status since" empty resolves to `today`; an inactive list entry of the same name counts as existing;
  - counts add up to `RowCount`.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~WellImportChecker"`. Expected: does not compile.
- [ ] **Step 3: Implement.** Lengths and ranges are read from the same consts and attributes the well DTOs use (`WellConsts`, the `[Range]` values on `CompletionFieldsDto` and `SaveWellboreDto`); where a value lives only in an attribute, copy the number with a comment naming the DTO, and add a test that reads the attribute by reflection and compares.
- [ ] **Step 4: Run.** Expected: pass.
- [ ] **Step 5: Add** `ImportWorldLoaderTests` (with a tenant, `WellsTestBase`): after `SeedBasicsAsync` and one well, the world holds them and nothing of another tenant. Implement the loader. Run; pass.
- [ ] **Step 6: Commit** "Stage 35: check a sheet of wells against what the organization has".

### Task 3: The template

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Application/Importing/WellImportTemplate.cs`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/Importing/WellImportTemplateTests.cs`

**Interfaces:**
- Consumes: `WellImportColumns`, `ImportWorld`, `SheetReader`, `WellImportChecker`.
- Produces: `static byte[] WellImportTemplate.Build(ImportWorld world)`; file name `wellstrap-wells-template.xlsx`.

- [ ] **Step 1: Write the failing tests:** the bytes open as a workbook with sheets "Wells", "Lists", "How to fill this in" in that order; row 1 of Wells is exactly `WellImportColumns.All` headings in order; row 2 is the example; Lists has the world's active statuses, classes and lift types under their headings; **the template read back by `SheetReader` and checked by `WellImportChecker` gives zero rows** (throws `NoRows`: the example is not a row); the template with one row typed under the example checks Good.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~WellImportTemplate"`. Expected: does not compile.
- [ ] **Step 3: Implement.** The third sheet says, in short lines: one row is one well; which four columns are needed; which three must match the Lists sheet; which names are added when new; that nothing already there is changed; the limits.
- [ ] **Step 4: Run.** Expected: pass. **Step 5: Commit** "Stage 35: the template".

### Task 4: The loader and the record

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Domain/Importing/WellImport.cs`
- Create: `src/WellheadDynamics.WellStrap.Application/Importing/WellImportLoader.cs`
- Modify: `WellStrapDbContext.cs` (table `WsWellImports`); migration `AddWellImports`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/Importing/WellImportLoaderTests.cs`

**Interfaces:**
- Consumes: `ReadyWell`, `ImportWorld`, and the existing `IOperatorsAppService`, the lease and battery services beside it, the lists service, `IWellsAppService.CreateAsync(CreateWellDto)`.
- Produces:
  - `WellImport : CreationAuditedAggregateRoot<Guid>, IMultiTenant { FileName (max 260), Wells, Operators, Leases, Batteries, Fields, Routes, Foremen, AlreadyHere, AtUtc }`.
  - `Task<WellImport> WellImportLoader.LoadAsync(IReadOnlyList<ReadyWell> ready, ImportWorld world, string fileName, int alreadyHere)`: adds new operators, then leases, batteries and list entries, then each well by building a `CreateWellDto` and calling the wells service; inserts and returns the record. It does no checking of its own.

- [ ] **Step 1: Write the failing tests** (`WellsTestBase`, a tenant, a workbook built in the test, read and checked for real):
  - a clean file of three wells under a new operator, two new leases, a new battery, a new field, route and foreman: afterwards each exists once; each well has its lease, number, API number, one wellbore with spud date, depth and position, one completion with its field, interests and regulatory ids, and a first assignment with status, class, lift type, battery, route and foreman effective on "Status since";
  - a well made by import equals one made by `IWellsAppService.CreateAsync` with the same values, compared field by field on the overview DTO but for ids and well number;
  - names that exist are reused: no second operator, and the existing spelling is kept;
  - the record's counts match what was added, and its file name is the one given, cut to 260;
  - loading the same file's check a second time after re-checking adds nothing (every row AlreadyHere, so `Ready` is empty and the record says 0 wells);
  - one tenant's load is not in another; a dedicated tenant's wells and record are in its own database (count read from the file).
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~WellImportLoader"`. Expected: does not compile.
- [ ] **Step 3: Implement,** add the table and `dotnet ef migrations add AddWellImports`; confirm the migration only creates `WsWellImports`.
- [ ] **Step 4: Run.** Expected: pass. `dotnet ef migrations has-pending-model-changes`: none.
- [ ] **Step 5: Commit** "Stage 35: load a checked sheet, and record it".

Note for the report: "all or nothing" rests on the request's database transaction. The test projects turn transactions off (SQLite), so a failure part way cannot be shown to leave nothing here; the load is preceded by a full check to make such a failure unexpected.

### Task 5: The service

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Application.Contracts/Importing/IWellImportAppService.cs`
- Create: `src/WellheadDynamics.WellStrap.Application/Importing/WellImportAppService.cs`
- Modify: `ApiRoutesTests.cs`, `EveryServiceMethodTests.cs`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/Importing/WellImportAppServiceTests.cs`

**Interfaces:**
- Produces:
  - `Task<WellImportPageDto> GetAsync()`: `{ MaxRows, MaxBytes, List<WellImportRecordDto> Loaded }` newest first; `WellImportRecordDto { Id, AtText, Who, FileName, AddedText, AlreadyHere }` with `AddedText` like "238 wells · 3 operators · 12 leases" (zero counts left out, singular when 1).
  - `Task<IRemoteStreamContent> GetTemplateAsync()`
  - `Task<WellImportCheckDto> CheckAsync(IRemoteStreamContent file)`
  - `Task<WellImportResultDto> LoadAsync(IRemoteStreamContent file)`: `{ Loaded (bool), Check, Record }`. When the fresh check has a wrong row: `Loaded = false`, nothing written, `Check` returned. Otherwise loads and returns `Record`.
  - Routes: `GET /api/app/well-import`, `GET /api/app/well-import/template`, `POST /api/app/well-import/check`, `POST /api/app/well-import/load`.

- [ ] **Step 1: Write the failing tests:**
  - check returns the verdicts and writes nothing (no operator, well or record afterwards);
  - load of a clean file returns `Loaded = true` and the page then lists the record with its words;
  - **a well of the file added by hand after the check**: load still succeeds for the others and that row is AlreadyHere; **a status deactivated or renamed after the check**: `Loaded = false`, nothing added, the check names the row;
  - a file over 5 MB is refused `TooBig` before it is read; a `.txt` name with workbook bytes is refused `NotAWorkbook`; workbook name with text bytes likewise;
  - without `Setup`, without `Wells.Edit`: `AbpAuthorizationException` on each of the four methods; a limited account (`LimitAsync`): `NotYours` on each; the host side: `TenantOnly`;
  - the template downloads with the tenant's lists and the right file name and content type.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~WellImportAppService"`. Expected: does not compile.
- [ ] **Step 3: Implement.** The stream is copied to memory with a hard stop at `MaxBytes + 1`.
- [ ] **Step 4: Add** the routes to `ApiRoutesTests` and the service to `EveryServiceMethodTests` (open: takes no well or battery id; needs an account with no limits). Run both; pass.
- [ ] **Step 5: Commit** "Stage 35: the import service".

### Task 6: The page

**Files:**
- Create: `react/src/features/setup/import/api.ts`, `ImportWellsPage.tsx`, `testData.ts`, `ImportWellsPage.test.tsx`
- Modify: `react/src/features/setup/SetupLayout.tsx`, `react/src/routes/router.tsx`, `react/src/test/render.tsx`, `react/src/lib/api/client.ts` only if it cannot send a `FormData` body as it is

**Interfaces:**
- Consumes: the four routes. Files go as `multipart/form-data` with the field name the generated route expects (`file`).
- Produces: route `/setup/import-wells`; Setup link "Import wells", shown with `WellStrap.Setup` and `WellStrap.Wells.Edit`.

- [ ] **Step 1: Write the failing tests** (msw):
  - the page explains itself, links the template (an `href` to the template route with `download`), shows the limits and the record of earlier loads, or "Nothing has been loaded yet.";
  - choosing a file posts it to check and shows the counts, the rows that are wrong or already here with their reasons, what would be added, look-alikes and ignored headings;
  - with a wrong row: the red sentence, and no Load button; "Choose another file" returns to the start;
  - with none wrong: "Ready to load." with the counts in words, and "Load N wells"; pressing it posts the same file to load, then shows "N wells added." with a link to Wells and refreshes the record;
  - load answered `loaded: false`: the sentence "Something changed since the file was checked. Nothing was added." and the new check, with no Load button;
  - a refusal (not a workbook, too big, missing column) shows its sentence at the first step;
  - "Show all N rows" shows the good rows as well; more than 50 listed rows are cut with "and N more";
  - a file not ending `.xlsx` is refused on the page without being sent.
- [ ] **Step 2: Run** `npx vitest run src/features/setup/import`. Expected: fail, module missing.
- [ ] **Step 3: Implement.** **Step 4: Run** the folder, then `npx vitest run` and `npx tsc -b` (restore `tsconfig.tsbuildinfo`). Expected: pass, clean.
- [ ] **Step 5: Commit** "Stage 35: the Import wells page".

### Task 7: Guides, a look, and the whole suite

**Files:**
- Modify: `docs/operations/first-run.md` (step 34: download the template, add three wells with a new lease, see the check, break a status and see the row, correct it, load, find the wells, load again and see them already here)
- Modify: `README.md` if it lists what the product does

- [ ] **Step 1:** Write the guide step.
- [ ] **Step 2:** Open the built template in a spreadsheet check: read it back in a throwaway test and print its three sheets; compare with the mockup.
- [ ] **Step 3:** Render the page's three states to pictures (temporary `zz-shots.test.tsx`, deleted after) and compare with the mockups.
- [ ] **Step 4:** Self-review of the whole diff against the spec and the Review Focus list; fix what is found, each fix with a test seen failing.
- [ ] **Step 5:** Full `dotnet test` in the background, nothing edited while it runs; web suite; `has-pending-model-changes`.
- [ ] **Step 6:** Commit. Report every ruling, deferred minor and unproved item. Halt and ask before pushing the build and opening the pull request.

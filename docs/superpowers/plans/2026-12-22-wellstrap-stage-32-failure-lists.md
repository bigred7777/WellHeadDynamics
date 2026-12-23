# Stage 32: Failure Pick Lists and Two Failure Reports Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** What failed and its cause are picked from two tenant-kept lists on a well event; text typed before is converted; two reports count failures and rank wells by them.

**Architecture:** Two new kinds of the existing name-only list (`ListItem`), so Setup, the in-use rule and the active/inactive rule come with them. `WellEvent` gains two nullable ids; the two text columns stay, unused, until a later stage. Conversion is a Domain service run by the data seeder for each tenant (so the upgrade command and tenant creation both run it, and it is tested on SQLite). The reports are two more `Report` classes.

**Tech Stack:** ABP 11.0.1, EF Core (one migration adding two columns), xUnit + Shouldly, React 19 + TanStack Query, Vitest + msw.

**Spec:** `docs/superpowers/specs/2026-12-22-wellstrap-stage-32-failure-lists-design.md`. Mockups: `docs/mockups/stage-32/`.

## Global Constraints

- Starter entries, exactly and in this order. What failed: Rods, Rod coupling, Polished rod, Pump, Tubing, Tubing anchor, Packer, Wellhead, Flowline, Pumping unit, Motor, Electrical, Other. Failure causes: Corrosion, Wear, Fatigue, Sand or solids, Scale, Paraffin, Gas interference, Mechanical damage, Installation, Unknown.
- Nothing typed on an event is lost by the upgrade.
- No name, wording or entry from the research data; no real equipment maker.
- A list entry's name is at most `ListConsts.MaxNameLength` (64); the old text allowed `WellEventConsts.MaxFailureLength` (120).
- A failure is a well event, not Drilling, dated in the range, with `WhatFailedId` or `FailureCauseId` set.
- The repeat mark is under 90 days: 89 marks, 90 does not.
- Every new app-service method is listed or walked in `EveryServiceMethodTests`; every route pinned in `ApiRoutesTests`.
- `git checkout react/tsconfig.tsbuildinfo` after `npx tsc -b`.
- Ask before pushing or opening a pull request.

## Review Focus

1. An event whose typed text matches a starter entry only by capitals or spacing ("  rods ") uses that entry and makes no new one.
2. Two tenants with the same typed text: each gets its own entry; a dedicated tenant's database is converted in that database.
3. An event with an inactive entry is saved again with other fields changed: accepted, entry kept.
4. A user who may see events but not job costs runs Failures: no cost figure anywhere, including the total and the workbook.
5. A well's failure just before the range counts for "days since the one before" but not in the range's failure count.

---

### Task 1: The two lists

**Files:**
- Modify: `src/WellheadDynamics.WellStrap.Domain.Shared/Lists/ListKind.cs` (`FailedItem = 14`, `FailureCause = 15`), `Domain/Lists/DefaultListsDataSeedContributor.cs`, `Domain/Settings/WellStrapSettings*.cs` (`FailureListsOffered`), `Domain/Wells/UsageCheckers.cs`, `react/src/features/setup/api.ts` (`listKinds`), `react/src/features/setup/lists.ts`
- Test: `test/…Tenancy.Tests/Lists/FailureListsTests.cs`, `react/src/features/setup/lists.test.ts` (or the Lists page test that enumerates kinds)

**Interfaces:**
- Produces: `ListKind.FailedItem`, `ListKind.FailureCause`; `DefaultListsDataSeedContributor.DefaultFailedItems`, `DefaultFailureCauses` (string arrays, the order above); React list keys `failed-item` ("What failed", singular "entry") and `failure-cause` ("Failure causes", singular "failure cause"), placed after `event-status`.
- The usage checker's lines for the two kinds are added in Task 2, where the columns exist; until then it answers false.

- [ ] **Step 1: Failing tests.** `A_new_tenant_has_the_starter_failure_lists` (names and order, all active); `An_upgrade_gives_them_to_a_tenant_made_before` (delete the entries and the setting, seed again, they are back); `A_removed_starter_entry_stays_removed` (delete one, seed again, still gone); React: the two keys are offered with their labels.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.Tenancy.Tests --filter FailureLists` — Expected: does not compile.
- [ ] **Step 3: Implement**, following `SeedEventListsAsync` exactly, under its own setting.
- [ ] **Step 4: Run** the filter and `--filter "Lists|DefaultLists"`; `npx vitest run src/features/setup` — Expected: pass.
- [ ] **Step 5: Commit** `Stage 32: what failed and failure causes as lists`

### Task 2: The event picks from them

**Files:**
- Modify: `Domain/Wells/Events/WellEvent.cs`, `WellEventManager.cs`, `Domain/Wells/UsageCheckers.cs`, `EntityFrameworkCore/…/WellStrapDbContext.cs`, new migration `AddFailurePicksToWellEvents`, `Application.Contracts/Wells/Events/WellEventDtos.cs`, `Application/Wells/Events/WellEventsAppService.cs`, `Application/Reports/Wells/WellEventReports.cs` (the What failed column shows the entry's name; a Cause column is added after it), `Domain/DemoData/DemoEventPlan.cs`, `DemoEventLoader.cs`, `react/src/features/wells/events/api.ts`, `EventDialog.tsx`, and every test that passes the old text
- Test: `test/…Tenancy.Tests/Wells/WellEventFailurePicksTests.cs`, `react/src/features/wells/events/EventDialog.test.tsx`

**Interfaces:**
- Consumes: the two `ListKind`s.
- Produces: `WellEventValues` with `Guid? WhatFailedId, Guid? FailureCauseId` in place of the two strings; `WellEvent.WhatFailedId`, `FailureCauseId`; the old strings kept as `WellEvent.WhatFailedText`, `FailureCauseText` (mapped to the existing columns `WhatFailed`, `FailureCause`, set by nothing but `ClearFailureText()` / `MoveFailureTextTo(Guid? whatFailedId, Guid? causeId, string? comments)` used in Task 3); DTO fields `whatFailedId`, `failureCauseId`, and on the read DTO `whatFailedName`, `failureCauseName`, `whatFailedActive`, `failureCauseActive`.
- Errors: the existing `WellEvents.UnknownReference` / `InactiveReference` with Field `"what failed"` and `"cause"`.

- [ ] **Step 1: Failing tests.** A pick of each kind saves and reads back with its name; a `FailedItem` given as the cause is refused (UnknownReference); another tenant's entry is refused; an inactive entry is refused on a new event and on an event that had another; an event that already has the inactive entry saves with other fields changed and keeps it; a Drilling event with either pick is refused as it was with text; deleting an entry an event uses is refused, and one no event uses is deleted; field entry on an event with picks leaves them. React: the dialog offers active entries in list order plus "(none)"; an event's own inactive entry is offered marked "(no longer offered)"; saving sends the ids.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.Tenancy.Tests --filter WellEventFailurePicks`; `npx vitest run src/features/wells/events` — Expected: fail to compile / fail.
- [ ] **Step 3: Implement.** Migration adds two nullable `uniqueidentifier` columns and an index on each; it touches nothing else. `dotnet ef migrations has-pending-model-changes` → none.
- [ ] **Step 4: Run** the filters, then `--filter "WellEvent|Events|Demo|UsageChecker|ApiRoutes|EveryServiceMethod"` and `npx vitest run`, `npx tsc -b` — Expected: pass.
- [ ] **Step 5: Commit** `Stage 32: an event picks what failed and the cause`

### Task 3: What was typed before

**Files:**
- Create: `Domain/Wells/Events/FailureTextConversion.cs`
- Modify: the data seed contributor that runs per tenant after the lists are seeded (`DefaultListsDataSeedContributor` calls it last, for a tenant only)
- Test: `test/…Tenancy.Tests/Wells/FailureTextConversionTests.cs`

**Interfaces:**
- Consumes: `WellEvent.WhatFailedText/FailureCauseText`, `MoveFailureTextTo`.
- Produces: `class FailureTextConversion : ITransientDependency { Task<int> ConvertAsync(Guid tenantId); }` returning the number of events changed. `static string Tidy(string typed)` (trim, runs of whitespace to one space).

- [ ] **Step 1: Failing tests** (text is put on events by a test-only repository write, as an upgrade would find it). `Three_spellings_become_one_inactive_entry` ("rod parted", "Rod  Parted ", "ROD PARTED" → one new entry named as first met by event date, inactive, three events point to it, text emptied); `Text_matching_a_starter_entry_uses_it` ("  rods " → Rods, no new entry, and Rods stays active); `Running_twice_changes_nothing` (second run returns 0, same entry count); `An_event_already_picked_is_left_alone`; `Text_too_long_for_a_name_is_cut_and_kept_in_comments` (100 characters → entry of 64, comments begin `What failed, as typed: <full text>` followed by the old comments; the same with `Cause, as typed:`; comments that would pass their own maximum are cut at the end, never at the typed text); `Each_tenant_gets_its_own_entries`; `A_dedicated_tenants_database_is_converted` (entry and event in the tenant's file, none in the host's); `Creating_a_tenant_and_upgrading_both_run_it` (text placed, `MigrateAsync` run, converted).
- [ ] **Step 2: Run** `--filter FailureTextConversion` — Expected: does not compile.
- [ ] **Step 3: Implement.** Events in date order then id; new entries get `SortOrder` after the last of their kind.
- [ ] **Step 4: Run** the filter and `--filter "MigrationReport|DatabaseCheck|Demo|Seed"` — Expected: pass.
- [ ] **Step 5: Commit** `Stage 32: text typed before becomes list entries`

### Task 4: The two reports

**Files:**
- Create: `Application/Reports/Wells/FailureReports.cs`
- Modify: `test/…Tenancy.Tests/Reports/EveryReportTests.cs` (50 → 52), the report catalogue test if keys are listed, `react` only if the Reports page lists reports by hand
- Test: `test/…Tenancy.Tests/Reports/FailureReportsTests.cs`

**Interfaces:**
- Consumes: `WellEvent.WhatFailedId/FailureCauseId`, `EventCost`, `JobCostTotals.Sum`, the downtime arithmetic of `DowntimeReport` (moved to a shared static if it is private).
- Produces:
  - `FailuresReport`: Key `failures`, Title `Failures`, Description `What failed and why, counted over a range of dates.`, Group Wells, DataPermission the well events one, `IsAggregate` true, `GroupLabel` `What failed`. Columns: `cause` "Cause"; `failures` "Failures" Integer Total; `wells` "Wells" Integer (not totalled); `daysDown` "Days down" Number 1 Total; `jobCost` "Job cost" Number 2 Total. Rows ordered by group failures descending then group name, within a group by failures descending then cause; "(not given)" for an unpicked side.
  - `FailureFrequencyReport`: Key `failure-frequency`, Title `Failure frequency by well`, Description `Which wells fail most often, and how soon after the time before.` Columns: `well`; `failures` Integer Total; `perYear` Number 1; `last` "Last failure" Date; `whatFailed`; `cause`; `daysSince` "Days since the one before" Integer; `daysDown` Number 1 Total. A row for a well whose last two failures are under 90 days apart carries `Note: "Failed again within 90 days"`.
- Job cost: filled only when the current user is granted `WellStrapPermissions.JobCosts.Default`; otherwise every cell of the column, its subtotals and total are empty.

- [ ] **Step 1: Failing tests.** Failures: counts by pair; distinct wells per line (two rod failures on one well → Failures 2, Wells 1); "(not given)" on each side; an event with neither pick, a Drilling event, and one dated outside the range are not counted; days down to now for a well still down; job cost summed per pair; with `TestPermissions.Deny(JobCosts.Default)` the column is empty everywhere while the other columns are unchanged; a well the user may not see is not counted. Frequency: order; per year = failures × 365 ÷ days in range, one decimal (2 failures in a 73-day range → 10.0); days since the one before reaching a failure before the range; blank with one failure ever; Note at 89 days, none at 90; a well with no failure in the range has no row. Every-report tests: 52, keys and titles distinct.
- [ ] **Step 2: Run** `--filter "FailureReports|EveryReport"` — Expected: does not compile / 50 ≠ 52.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `--filter "Report"` — Expected: pass.
- [ ] **Step 5: Commit** `Stage 32: Failures and Failure frequency by well`

### Task 5: Demo data, words, and the whole thing looked at

**Files:**
- Modify: `Domain/DemoData/DemoEventPlan.cs` (picks from the starter lists by name; some events with only one side; one well with two failures under 90 days apart), demo tests that count events or reports, `README.md` and any doc or website line that gives the number of reports (50 → 52), `docs/mockups/README.md` if it lists stages
- Test: the demo data tests

- [ ] **Step 1: Failing test** `The_demo_has_failures_for_both_reports`: after the demo load, Failures has at least three groups and a "(not given)", and Failure frequency has at least one row with the Note.
- [ ] **Step 2: Run** `--filter Demo` — Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `--filter Demo` (pass); `grep -rn "50 reports\|fifty reports\|Fifty reports" README.md docs website react/src src` and correct each to 52; `dotnet ef migrations has-pending-model-changes` (none).
- [ ] **Step 5:** Look at the built screens in headless Chrome against the mockups: the event dialog (with picks, and with an inactive entry), Setup → Lists with each new list, both reports on screen. Temporary `react/src/zz-shots.test.tsx`, deleted after.
- [ ] **Step 6:** Full `dotnet test` (about 33 minutes, nothing edited while it runs) and `npx vitest run` — Expected: six `Passed!` lines; all web tests pass.
- [ ] **Step 7: Commit** `Stage 32: demo data picks its failures; fifty-two reports`

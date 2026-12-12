# Stage 20: dated interests Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task, inline. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A completion's interests become a dated history, and each day's net volume and net target uses the interests in force that day.

**Architecture:** `CompletionInterest` is a child of the `Completion` aggregate, like `CompletionAssignment`. `InterestRules` answers "the interests on a day". `NetRules.Period` takes each day's interests with the day. One migration creates the table, moves each completion's present interests into a first entry and drops the three columns. Screens and reports read interests only through `InterestRules`.

**Tech Stack:** ABP 11, EF Core (SQL Server; SQLite in tests), React 19, Vitest, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-12-wellstrap-stage-20-dated-interests-design.md`. Mockups: `docs/mockups/stage-20/`.

## Global Constraints

- Fractions 0 to 1, precision (9, 8), as the columns they replace. The screen shows and takes percentages.
- "Today" is `TenantClock.Today`; no other clock read.
- Error codes: existing `WellStrap:Completions:InterestOutOfRange`; new `WellStrap:Completions:InterestFutureDate`, `WellStrap:Completions:InterestDuplicateDate`, each with a sentence in `en.json`.
- No code reads a completion's interests except through `InterestRules`.
- After the migration a completion's net for any range equals what it was before.
- `EveryServiceMethodTests` and `ApiRoutesTests` list the new methods and routes.
- The old system is "research data". No real agency, form, state or equipment maker is named.
- Full `dotnet test` runs alone with no edits meanwhile. No prettier. `git checkout react/tsconfig.tsbuildinfo` after `tsc -b`.

## Review Focus

1. A range that starts before a completion's first entry: net is blank for those days and summed for the rest; the total is not blank.
2. An entry with one interest empty (say net gas): net gas is blank from that day, net oil is not.
3. A completion whose only assignment is dated after some allocated days (cannot normally happen, but data can be odd): the upgrade must not lose net for days it had; the first entry is dated the earliest of first assignment and first allocation day.
4. Correcting an entry's date so it would pass another entry's date: allowed (entries are ordered by date, not by position), unless the date is taken.
5. A completion with several entries deleted down to none: the section says "No interests entered" and net is blank everywhere.

---

### Task 1: The rules (domain, no storage yet)

**Files:**
- Create: `Domain/Wells/CompletionInterest.cs`, `Domain/Production/InterestRules.cs`
- Modify: `Domain/Wells/Completion.cs`, `Domain/Production/NetRules.cs`, `Domain.Shared/WellStrapDomainErrorCodes.cs`, `Localization/WellStrap/en.json`
- Test: `Domain.Tests/Production/InterestRulesTests.cs`, `Domain.Tests/Production/NetRulesTests.cs`, `Domain.Tests/Wells/CompletionInterestTests.cs`

**Interfaces:**
- Produces:
  - `class CompletionInterest : AuditedEntity<Guid>, IMultiTenant { Guid CompletionId; DateOnly EffectiveDate; decimal? Working; decimal? NetOil; decimal? NetGas; string? Comments; Interests ToInterests(); }`
  - `Completion.Interests : IReadOnlyCollection<CompletionInterest>`; `CompletionInterest RecordInterest(Guid id, DateOnly from, Interests values, string? comments, DateOnly today)`; `void CorrectInterest(Guid entryId, DateOnly from, Interests values, string? comments, DateOnly today)`; `void RemoveInterest(Guid entryId)`. `SetInterests` and the three properties stay until Task 2.
  - `record InterestEntry(DateOnly From, Interests Interests)`; `static class InterestRules { static readonly Interests None; Interests On(IEnumerable<InterestEntry> entries, DateOnly day); InterestEntry? InForce(entries, day); DateOnly? FirstChangeWithin(entries, DateOnly from, DateOnly to); }` (`FirstChangeWithin` is the earliest entry dated after `from` and on or before `to`).
  - `record DayFigures(Volumes Gross, Volumes? Target, Interests Interests)`; `NetRules.Period(IEnumerable<DayFigures> days)`; `PeriodFigures` gains `Interests Known` (per interest, non-null when it was entered on at least one counted day; the value of the last such day). `NetTotal(net, interest)` keeps its meaning with `Known`.

- [ ] **Step 1:** Failing tests: `On` before the first entry is `None`; on an entry's own date; between two; after the last; unordered input; an all-empty entry. `FirstChangeWithin` (none; one inside; one exactly on `from` does not count; one on `to` does). `Period` across a change equals the two parts at their own interests (the mockup's figures: 31 days of 12 at 0.7175 and 30 at 0.615 give net oil 488.31; water 6 a day at 0.875 then 0.75 gives 297.75); Review Focus 1 and 2. `RecordInterest` refuses a future date, a date already used and a fraction outside 0 to 1; `CorrectInterest` may move a date past another (Review Focus 4) but not onto one; `RemoveInterest` of the only entry.
- [ ] **Step 2:** Run `t test/WellheadDynamics.WellStrap.Domain.Tests --filter "InterestRules|NetRules|CompletionInterest"`. Expected: FAIL (types missing).
- [ ] **Step 3:** Implement. Existing callers of `Period(days, interests)` are updated to put the same interests on every day, so nothing else changes yet.
- [ ] **Step 4:** Run the whole Domain project: PASS.
- [ ] **Step 5:** Commit `feat: interests in force on a day, and net by each day's interests`.

### Task 2: Storage, the upgrade, and every reader

**Files:**
- Create: `EntityFrameworkCore/Migrations/…_DatedInterests.cs`, `EntityFrameworkCore/EntityFrameworkCore/InterestUpgradeSql.cs`, `Domain/Production/InterestReader.cs`
- Modify: `WellStrapDbContext.cs`, `Domain/Wells/Completion.cs` (remove the three properties and `SetInterests`), `Domain/Wells/CompletionManager.cs`, `Application/Production/ProductionAppService.cs`, `Application/Reports/WellProduction/NetAndTargetReports.cs`, `Application/Reports/Wells/InterestReports.cs`, `Application/Wells/WellsAppService.cs`, `Application.Contracts/Wells/WellDtos.cs`, `Domain/DemoData/DemoDataLoader.cs`
- Test: `Tenancy.Tests/Wells/InterestUpgradeTests.cs`, `Tenancy.Tests/Production/NetAcrossAChangeTests.cs`, existing net and report tests

**Interfaces:**
- Produces:
  - Table `WsCompletionInterests`, unique index `(CompletionId, EffectiveDate)`, cascade delete with the completion.
  - `InterestUpgradeSql.Move(string newId)` returns the INSERT … SELECT that makes each completion's first entry from the old columns, dated the earliest of its first assignment and its first allocated day; the migration calls it with `"NEWID()"` between creating the table and dropping the columns.
  - `class InterestReader : ITransientDependency { Task<ILookup<Guid, InterestEntry>> ForAsync(IReadOnlyCollection<Guid> completionIds); }` (entries in date order).
  - `CompletionDto` loses the three fields and gains `Interests` (`InterestEntryDto { Id, EffectiveDate, WorkingInterest, NetOilInterest, NetGasInterest, Comments }`, newest first) and `CurrentInterest` (the entry in force today or null). `SaveCompletionDto` keeps the three fields for create only.
  - The production DTO's `WorkingInterest`, `NetOilInterest`, `NetGasInterest` are those in force on the last day of the range asked for; it gains `InterestChangedOn` (`DateOnly?`).

- [ ] **Step 1:** Failing tests:
  - `InterestUpgradeTests.The_first_entry_carries_the_old_interests_from_the_first_record`: on a SQLite tenant, add the three old columns by hand (`ALTER TABLE … ADD`), fill them for three completions (all three interests; one only; none), delete any entries, run `InterestUpgradeSql.Move(<a SQLite id expression>)`: the first two get one entry each with those values dated their first assignment; the third gets none. `…and_from_the_first_allocated_day_when_that_is_earlier` (Review Focus 3).
  - `NetAcrossAChangeTests`: the well production tab's month figures, the battery month, the well history and both net reports for a completion whose interests change mid-range match the sum of the parts; a range wholly before the first entry is blank; `InterestChangedOn` is set only when a change falls inside the range.
  - Existing tests that set interests switch to a helper `SetInterestsAsync(completion, from, w, o, g)` in `WellsTestBase`.
- [ ] **Step 2:** Run those. Expected: FAIL.
- [ ] **Step 3:** Implement; add the migration with `dotnet ef migrations add DatedInterests`, then put the `migrationBuilder.Sql(InterestUpgradeSql.Move("NEWID()"))` call between the create and the drops, and write the Down (re-add the columns, fill them from each completion's latest entry, drop the table).
- [ ] **Step 4:** Run `t $TEN --filter "Interest|Net|Target|Production|Report"` (long; alone). Expected: PASS. `has-pending-model-changes`: none.
- [ ] **Step 5:** Commit `feat: a completion's interests are a dated history`.

### Task 3: Recording, correcting and deleting

**Files:**
- Modify: `Application.Contracts/Wells/IWellsAppService.cs`, `WellDtos.cs`, `Application/Wells/WellsAppService.cs`
- Test: `Tenancy.Tests/Wells/InterestEntriesTests.cs`, guard and route tests

**Interfaces:**
- Produces (all `[Authorize(Wells.Edit)]`, scoped to the well):
  - `Task<WellOverviewDto> RecordInterestAsync(Guid id, Guid completionId, SaveInterestDto input)` → `POST /api/app/wells/{id}/record-interest/{completionId}`
  - `Task<WellOverviewDto> CorrectInterestAsync(Guid id, Guid completionId, Guid entryId, SaveInterestDto input)` → PUT
  - `Task<WellOverviewDto> DeleteInterestAsync(Guid id, Guid completionId, Guid entryId)` → DELETE
  - `SaveInterestDto { DateOnly EffectiveDate; decimal? WorkingInterest, NetOilInterest, NetGasInterest ([Range(0,1)]); string? Comments }`
  - `CompletionDto.ClosedThrough` (`DateOnly?`) and `ClosedBatteryName`: the latest closed-through day among the batteries the completion has flowed to, for the dialog's note.

- [ ] **Step 1:** Failing tests: record, correct, delete round trip through the overview; refusals (future, duplicate, out of range) by code; view-only and field-entry users are refused; a well outside access is not found; `ClosedThrough` is the battery's closed day and null when nothing is closed; deleting down to none (Review Focus 5).
- [ ] **Step 2–4:** RED, implement, GREEN with `--filter "InterestEntries|EveryServiceMethod"` and Host `ApiRoutesTests`.
- [ ] **Step 5:** Commit `feat: record, correct and delete a completion's interests`.

### Task 4: Reports and demo data

**Files:**
- Modify: `Application/Reports/Wells/InterestReports.cs`, `Application/Reports/WellProduction/NetAndTargetReports.cs`, the report definitions, `Domain/DemoData/DemoDataPlan.cs`, `DemoDataLoader.cs`
- Test: `Tenancy.Tests/Reports/InterestReportsTests.cs`, `NetAndTargetReportsTests.cs`, `Tenancy.Tests/DemoData/*`

- [ ] **Step 1:** Failing tests: the listing takes `AsOf` (default today), shows interests and status on that date and a "Since" column, before/on/after a change; the net reports' interest column reads "changed {date}" when a change falls in the range; the demo tenant has exactly three completions with two entries, the second about four months before the end of the data, inside closed days.
- [ ] **Step 2–4:** RED, implement, GREEN with `--filter "InterestReports|NetAndTarget|EveryReport|Demo"`.
- [ ] **Step 5:** Commit `feat: the interest listing as of a date, and demo interests that changed`.

### Task 5: React

**Files:**
- Create: `react/src/features/wells/InterestsSection.tsx`, `InterestDialog.tsx`, tests
- Modify: `features/wells/api.ts`, `WellOverviewPage.tsx`, `CompletionDialog.tsx`, `WellFormFields.tsx`, `testData.ts`, `features/production/api.ts`, `detail/ProductionTab.tsx`, `features/reports/*` (the `AsOf` parameter if the page needs a new control), `lib/api/errors.ts`

- [ ] **Step 1:** Failing tests: the section shows the interests in force, "Since", and the history newest first as percentages; "No interests entered" with none; the button, Correct and Delete only with Edit; the dialog starts on today, converts percentages to fractions (75 → 0.75, empty → null), shows the closed note only when `closedThrough >= From`, shows a refusal and stays open; Delete asks first; "Edit completion" has no interest fields and "Add a completion" has them; the Production tab says "Interest changed {date}" when `interestChangedOn` is set.
- [ ] **Step 2–4:** RED, implement, GREEN: `npx vitest run src/features/wells src/features/production src/features/reports`; `npx tsc -b` clean.
- [ ] **Step 5:** Commit `feat(react): a completion's interests and their history on the well`.

### Task 6: Docs, website pictures, whole-suite checks

- [ ] **Step 1:** Screenshots of the section and both dialogs at desktop and phone width; fix what they show.
- [ ] **Step 2:** Guide step 28; "16. As built" in the stage 20 design; the parent design's stage row and its open item on dated interests; the three stage 20 pictures on the website's screens page.
- [ ] **Step 3:** `cd react && npm test && npx tsc -b && npm run build`; `dotnet test` alone; `dotnet ef migrations has-pending-model-changes`.
- [ ] **Step 4:** Self-review against the design; fix Critical/Important test-first; ledger minors.
- [ ] **Step 5:** Commit `docs: stage 20 as built, guide step 28, and its screens on the website`.

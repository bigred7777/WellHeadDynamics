# Stage 23: reports on a large tenant — implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The well list report for a user limited to nearly every well of a 30,000-well tenant finishes in seconds, with no report showing anything different.

**Architecture:** `ReportWorld` keeps a lookup from well to its completions, and reads a limited user's wells and completions either with the id list (small scopes) or whole-tenant-then-filter (large scopes). Both paths end in the same in-memory filter.

**Tech stack:** ABP 11, EF Core, xUnit; the stage 22 check project for measurements.

**Spec:** `docs/superpowers/specs/2026-12-13-wellstrap-stage-23-report-speed-design.md`

## Global constraints

- No report's rows, totals, names or order change for any user.
- A limited user's world holds only wells in their scope, by either path.
- No migration; no screen changes; no mockups.
- The research data is not named anywhere.

## Review focus

1. A limited user above the switch-over point sending a filter id (well, lease, operator) outside their scope gets what they get today: not found, or no rows, and no name. → Task 2 test.
2. A well with no completion and a well with several keep their place and order in `CompletionsOf`. → Task 1 test.
3. A completion whose well is outside the scope is not in `World.Completions` on the whole-tenant path. → Task 2 test.
4. A user limited to nothing (empty set) reads nothing by either path. → Task 2 test.
5. The switch-over value is exactly at the boundary (count == point uses the id list). → Task 2 test.

---

### Task 1: completions looked up by well

**Files:** Modify `src/WellheadDynamics.WellStrap.Application/Reports/ReportWorld.cs`; Test `test/WellheadDynamics.WellStrap.Tenancy.Tests/Reports/ReportWorldTests.cs` (create), `test/WellheadDynamics.WellStrap.SqlServer.Check` not touched.

**Interfaces:** Produces `ReportWorld.CompletionsOf(Guid wellId)` — same signature, same result and order (by completion number), answered from a lookup built in `LoadAsync`.

- [ ] Step 1: Tests. `CompletionsOf_gives_a_wells_completions_in_number_order` (a well with two completions added out of order, one with one, an id with none → empty). `Building_the_well_list_for_many_wells_does_not_search_every_completion_per_well`: 10,000 wells via `LargeTenantTestBase.BuildLargeTenantAsync`, unlimited; time `new WellListReport().RunAsync(context)`; assert under 1 second.
- [ ] Step 2: Run. Expected: the first passes already (it pins behaviour); the second FAILS at about 3 s.
- [ ] Step 3: Build the lookup at the end of `LoadAsync`; `CompletionsOf` reads it.
- [ ] Step 4: Run both, plus `--filter Reports`. Expected: PASS.
- [ ] Step 5: Commit `perf: a report finds a well's completions by lookup, not by searching them all`.

### Task 2: reading a large scope without the id list

**Files:** Create `src/.../Application/Reports/ReportWorldOptions.cs`; Modify `ReportWorld.cs`; Test `ReportWorldTests.cs`, `EveryReportTests.cs`.

**Interfaces:** Produces `ReportWorldOptions { int ManyWells }` (default set by measurement in step 5), read through `IOptions<ReportWorldOptions>`; `LoadAsync(visibleWells, visibleBatteries)` unchanged in signature.

- [ ] Step 1: Tests. In `EveryReportTests`: `Every_report_gives_a_limited_user_the_same_rows_however_their_wells_are_read` — for each of the 50 reports as the route-one user, rows with `ManyWells = 0` equal rows with `ManyWells = int.MaxValue` (cells, well id, battery id, group, in order). In `ReportWorldTests`, with `ManyWells = 0`: the world of a route-limited user holds no well and no completion outside the scope; a user limited to nothing holds none; a report needing a well, asked for one outside the scope, throws `EntityNotFoundException`; a lease filter for a lease outside the scope gives no rows and the filter text says "not found". Boundary: with `ManyWells` equal to the visible count the id list is used (assert through `RowsRead.Commands` that the wells query carries the ids), one fewer and it is not.
- [ ] Step 2: Run. Expected: FAIL to compile (no options), then the boundary test fails.
- [ ] Step 3: Implement: when `visibleWells != null && visibleWells.Count > ManyWells`, read all wells and all completions and filter by `visibleWells` before building `Wells` and `Completions`.
- [ ] Step 4: Run `--filter Reports`. Expected: PASS.
- [ ] Step 5: Measure both paths at visible counts 100, 500, 2,000, 5,000 of a 10,000-well tenant (temporary probe, deleted after); set the default `ManyWells` where they cross; ledger the table.
- [ ] Step 6: Commit `perf: a report reads a large scope's wells once and keeps the user's`.

### Task 3: the check times the two parts; docs; whole suite

**Files:** Modify `test/.../SqlServer.Check/TheCheck.cs`; the stage 23 design ("As built"); the stage 22 design (the owner's passing run); the parent design (stage row, open items); `docs/operations/first-run.md` (the check's section: ten measurements).

- [ ] Step 1: `MeasureAsync` adds, per user, "the report: reading" and "the report: building rows" (scope + `ReportWorld.LoadAsync`, then context + `WellListReport.RunAsync`), each in its own unit of work.
- [ ] Step 2: Run the check on the test database at 2,000 and at 30,000 wells; record the 30,000 figures beside stage 22's 225 s in "As built".
- [ ] Step 3: Docs as listed. Say plainly that the SQL Server figure is unknown until the owner reruns.
- [ ] Step 4: `dotnet test` alone; `has-pending-model-changes` reports none. Self-review; ledger.
- [ ] Step 5: Commit `test: the check times a report's reading and row building; stage 23 as built`.

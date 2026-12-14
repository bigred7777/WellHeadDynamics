# Stage 25: reports read without tracking — implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A report run no longer pays for auditing to look through everything it read.

**Architecture:** `ReportWorld` reads through ABP's read-only repositories, which do not track what they read. Nothing else changes.

**Tech stack:** ABP 11, EF Core, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-13-wellstrap-stage-25-report-untracked-design.md`

## Global constraints

- No report's rows change. Auditing is not switched off or narrowed.
- No migration; no screens; no mockups. The research data is not named.

## Review focus

1. A child collection (a well's wellbores, a completion's history and interests) still arrives whole when read untracked. → every-report row tests.
2. A report that reads the same entity through two questions gets two objects, not one; nothing may compare by reference. → every-report row tests, both reading paths.
3. Something tracked by an earlier step of the same request stays tracked; only the report's reads are untracked. → the test counts what the report adds.
4. The `GetCountAsync` in the large-share rule still works on a read-only repository. → stage 23's share test.
5. A read that bypasses `ReportWorld` (a domain service a report calls) still tracks. → the nothing-tracked test names the report.

---

### Task 1: untracked reads, proved and built

**Files:** Modify `src/WellheadDynamics.WellStrap.Application/Reports/ReportWorld.cs`; Test `test/WellheadDynamics.WellStrap.Tenancy.Tests/Reports/EveryReportTests.cs`, `ReportWorldTests.cs`; docs: the stage 25 design ("As built"), the parent design (stage row, open items).

- [ ] Step 1: Tests. `Running_a_report_leaves_nothing_it_read_under_watch` in `EveryReportTests`: for each report, unlimited and limited, in its own unit of work, the change tracker's entry count after the run equals the count before. `The_well_list_report_through_the_service_does_not_pay_to_have_its_reading_watched` in `ReportWorldTests`: 10,000 wells, the nearly-every-well user, `IReportsAppService.RunAsync` under 2.5 s.
- [ ] Step 2: Run. Expected: both FAIL (entries added; 4 to 5 s).
- [ ] Step 3: `ListAsync`, `AllAsync` and the direct reads in `LoadAsync` use `IReadOnlyRepository<T, Guid>`.
- [ ] Step 4: Run `--filter Reports`. Expected: PASS, including every existing report test.
- [ ] Step 5: The check on the test database at 30,000 wells; record beside 14.1 s in "As built". Docs.
- [ ] Step 6: `dotnet test` alone; no pending model changes. Self-review; ledger.
- [ ] Step 7: Commit `perf: reports read without tracking, so auditing has nothing to look through`.

# Stage 21: two small speed fixes Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task, inline. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A request reads a tenant's profile row at most once, and a limited user's scope can be answered from indexes on the completion history.

**Architecture:** The tenant store keeps "is this tenant's profile active" in the current unit of work's items, dropped by the profile repository's writes. `AccessScope.ReachAsync` asks for wells through an assignment once per kind. One migration adds four indexes.

**Tech Stack:** ABP 11, EF Core (SQL Server; SQLite in tests), xUnit.

**Spec:** `docs/superpowers/specs/2026-12-12-wellstrap-stage-21-small-speed-fixes-design.md`

## Global Constraints

- Nothing is kept beyond one unit of work. With no unit of work, the profile row is read every time.
- No answer changes: stage 18's `ScopeMatchesReference*` tests pass untouched and `ScopeIsProportionalTests`' bounds are not raised.
- One migration, indexes only. `dotnet ef migrations has-pending-model-changes` reports none afterwards.
- The old system is "research data". Full `dotnet test` runs alone with no edits meanwhile.

## Review Focus

1. A tenant switched off in one unit of work is refused in the next, on both tiers.
2. A unit of work that switches a tenant off and then resolves it again sees it off.
3. Two tenants resolved in one unit of work (a host-side job walking tenants) each get their own answer.
4. A user with only leases or operators assigned asks no per-kind question at all.
5. A user with all four kinds assigned gets the union, with a well reached by two kinds counted once.

---

### Task 1: The profile row once per unit of work

**Files:**
- Create: `Domain/Tenants/TenantActiveMemo.cs`
- Modify: `Domain/Tenants/WellStrapTenantStore.cs`, `Domain/Tenants/TenantProfileRepository.cs`
- Test: `Tenancy.Tests/Tenants/TenantProfileReadTests.cs`

**Interfaces:**
- Produces: `static class TenantActiveMemo { bool? Get(IUnitOfWork? uow, Guid tenantId); void Set(IUnitOfWork? uow, Guid tenantId, bool active); void Forget(IUnitOfWork? uow, Guid tenantId); }`
- Consumes: `RowsRead` (stage 18), extended with `RowsRead.Commands(Func<Task>, string containing)` returning how many commands whose text contains the fragment ran.

- [ ] **Step 1:** Failing tests: `A_unit_of_work_reads_the_profile_once` (inside one unit of work in a tenant, read wells, leases, batteries and list items through their repositories: commands naming `WsTenantProfiles` ≤ 1); `Each_tenant_in_a_unit_of_work_has_its_own_answer` (Review Focus 3); `A_tenant_switched_off_is_refused_in_the_next_unit_of_work` on both tiers (Focus 1); `A_switch_inside_a_unit_of_work_is_seen_in_it` (Focus 2: `ITenantStore.FindAsync(id)` active, deactivate through `ITenantProfileRepository.UpdateAsync`, `FindAsync` again inactive); `Outside_a_unit_of_work_every_check_reads_the_row`.
- [ ] **Step 2:** Run `t $TEN --filter "TenantProfileRead"`. Expected: the first fails (several reads); note which others already pass.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run `--filter "TenantProfileRead|TenantAdmin|Isolation|Harness"`. Expected: PASS.
- [ ] **Step 5:** Commit `perf: a request reads the tenant's profile row once`.

### Task 2: Indexes, and one question per kind

**Files:**
- Modify: `Domain/Access/AccessScope.cs` (`ReachAsync`), `EntityFrameworkCore/EntityFrameworkCore/WellStrapDbContext.cs`
- Create: migration `AddAssignmentScopeIndexes`
- Test: `Tenancy.Tests/Access/ScopeUsesIndexesTests.cs`, existing `Scope*` tests

**Interfaces:**
- Produces: indexes on `WsCompletionAssignments` `(RouteId, CompletionId, EffectiveDate)`, `(BatteryId, …)`, `(ForemanId, …)`, `(SuperintendentId, …)`.

- [ ] **Step 1:** Failing test `Each_kind_is_answered_from_its_own_index`: with `RowsRead` recording command texts, run the scope for a selection of one route, one battery, one foreman and one superintendent; for each recorded command that filters the history by one of the four columns, `EXPLAIN QUERY PLAN <command>` (parameters inlined) names `IX_WsCompletionAssignments_<Column>…`; and four such commands ran. Also `Only_leases_assigned_asks_nothing_by_kind` (Focus 4) and `A_well_reached_two_ways_is_counted_once` (Focus 5).
- [ ] **Step 2:** Run `--filter "ScopeUsesIndexes"`. Expected: FAIL (one command with "or", no such index).
- [ ] **Step 3:** Implement; `dotnet ef migrations add AddAssignmentScopeIndexes`; check Up only creates four indexes.
- [ ] **Step 4:** Run `--filter "FullyQualifiedName~Tenancy.Access"`. Expected: PASS with the stage 18 bounds unchanged. `has-pending-model-changes`: none.
- [ ] **Step 5:** Commit `perf: the access scope asks the history by indexed columns`.

### Task 3: Write up and verify

- [ ] **Step 1:** "8. As built" in the stage 21 design (with the read counts before and after, and the plain statement that SQL Server's plan was not checked); the parent design's stage row and its stage 18 open item (two of its three points are now done).
- [ ] **Step 2:** `dotnet test` alone; `dotnet ef migrations has-pending-model-changes`. The React app is untouched and is not re-run.
- [ ] **Step 3:** Self-review against the design; fix Critical/Important test-first; ledger minors.
- [ ] **Step 4:** Commit `docs: stage 21 as built`.

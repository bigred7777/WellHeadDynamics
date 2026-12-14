# Stage 26: more ways to limit a user — implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A user can also be limited by area office, engineer, well group, status and single wells, with every promise of stage 5 holding for them.

**Architecture:** Five more `AccessKind` values. Three join the scope's one united question on the record in force today; well group and single well are asked of the wells table. Storage, the per-request memo and how a limit is applied do not change.

**Tech stack:** ABP 11, EF Core (one index migration), React 19 + TanStack Query, xUnit, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-14-wellstrap-stage-26-more-access-kinds-design.md`; mockups `docs/mockups/stage-26/`.

## Global constraints

- Existing `AccessKind` numbers do not change: `AreaOffice = 7, Engineer = 8, WellGroup = 9, Status = 10, Well = 11`.
- Kinds only add. Matched on today, in the tenant's zone. A well is seen if any completion matches.
- No new kind reaches a battery directly.
- Losing an assignment never widens what someone sees.
- The scope reads in proportion to what the user sees, not the tenant.
- No real agency, form, state or equipment maker named; the research data is not named.

## Review focus

1. A status assigned to a user is deleted: they stay limited and see fewer wells, never all. → Task 2.
2. A single well assigned by an id from another tenant, or that does not exist, is refused on save and reaches nothing. → Task 2.
3. A well with two completions, one matching an assigned engineer and one not; and a record dated tomorrow. → Task 1.
4. A user limited only by a status sees a well created by someone else in that status at once, and loses it the day its status changes. → Task 1.
5. The well search for an administrator who is themselves limited returns only wells they can see. → Task 2.

---

### Task 1: the scope reaches the five new kinds

**Files:** Modify `src/.../Domain.Shared/Access/AccessKind.cs`, `src/.../Domain/Access/AccessScope.cs`, `src/.../EntityFrameworkCore/EntityFrameworkCore/WellStrapDbContext.cs` (+ migration `IndexWellGroup`); Test `test/.../Tenancy.Tests/Access/{MoreKindsScopeTests.cs (create), ReferenceReach.cs, ScopeMatchesReferenceTests.cs, ScopeIsProportionalTests.cs, ScopeUsesIndexesTests.cs, AccessTestBase.cs}`.

**Interfaces:** Produces the five enum values; `AccessScope.VisibleWellIdsAsync/VisibleBatteryIdsAsync/WouldSeeAsync` honour them. `LimitAsync(user, (AccessKind, id)...)` already takes any kind.

- [ ] Step 1: Tests in `MoreKindsScopeTests`: for each of area office, engineer, status — sees exactly the wells whose record in force today names it; not one dated tomorrow; a two-completion well if either matches; the batteries those wells feed and no other. Well group: the wells in it. Well: the named wells, and nothing for an id that is not a well. Kinds add (route + single well elsewhere). `WouldSeeAsync` for each of the five. Extend `ReferenceReach` (plain method) with the five and the reference test's random selections to all eleven kinds.
- [ ] Step 2: Run. Expected: FAIL to compile (no enum values).
- [ ] Step 3: Enum values; `ReachAsync` adds three branches to `byKind`, a well-group query and the assigned well ids (existing in this tenant); `Names`/`WouldSeeAsync` add the five; index on `Well.WellGroupId`; migration.
- [ ] Step 4: Run `--filter Access`. Expected: PASS.
- [ ] Step 5: Proportion tests on 30,000 wells: an engineer with 40 wells and a status with 40 wells ≤ 400 rows read each; 25 single wells ≤ 250. Index test: the well-group question uses `IX_WsWells_WellGroupId`; area office, engineer and status use theirs.
- [ ] Step 6: Run. Expected: PASS. `has-pending-model-changes` none.
- [ ] Step 7: Commit `feat: the scope reaches wells by area office, engineer, well group, status and name`.

### Task 2: assigning them — the service

**Files:** Modify `src/.../Application.Contracts/Access/UserAccessDtos.cs`, `IUserAccessAppService.cs`, `src/.../Application/Access/UserAccessAppService.cs`, `src/.../Application/Lists/ListsAppService.cs` (status delete → cleaner), `src/.../Application/Wells/WellsAppService.cs` (well delete → cleaner), `en.json`; Test `UserAccessAppServiceTests.cs`, `EveryServiceMethodTests.cs`, `Reports/EveryReportTests.cs`, `test/.../HttpApi.Host.Tests/ApiRoutesTests.cs`.

**Interfaces:**
- `UserAccessDto` gains `AreaOfficeIds, EngineerIds, WellGroupIds, StatusIds, WellIds : List<Guid>` and, on read, `Wells : List<AccessWellDto>` (`Id, Name, LeaseName`) for the chosen wells.
- `UserAccessSummaryDto` gains `AreaOffices, Engineers, WellGroups, Statuses, Wells : int`.
- `IUserAccessAppService.SearchWellsAsync(string filter) : ListResultDto<AccessWellDto>` → `GET /api/app/user-access/search-wells?filter=`; fewer than two characters → empty; at most 20; within the caller's own scope; same permission as the rest of the service.
- `MyAccessDto.Assigned` names the new kinds; wells by name.

- [ ] Step 1: Tests: save and read back each new kind; an id of the wrong list kind, of another tenant, or not existing is refused with the existing "not found in this tenant" code; summary counts; preview counts; `GetMineAsync` names; search (two letters, twenty at most, by name and by number, only wells the caller sees, nothing across tenants); deleting an area office, engineer, well group, status and well removes its assignments and the user stays limited; the every-service and every-report guards run once more for a user limited by one status and one single well; the route is pinned.
- [ ] Step 2: Run. Expected: FAIL to compile.
- [ ] Step 3: Implement.
- [ ] Step 4: Run `--filter "Access|Reports|ApiRoutes"`. Expected: PASS.
- [ ] Step 5: Commit `feat: assign area offices, engineers, well groups, statuses and single wells to a user`.

### Task 3: the screens

**Files:** Modify `react/src/features/users/{AccessDialog.tsx, accessApi.ts, accessText.ts, accessTestData.ts}` and their tests, `react/src/features/access/{AccessNote.tsx, myAccess.ts}` and test; Create `react/src/features/users/WellPicker.tsx` (+ test).

- [ ] Step 1: Tests: the dialog shows "More ways" with four pickers and the well search only under "Only what is assigned"; search asks the server from two letters, lists matches, marks one already added, adds, removes; save sends the five id lists; `accessSummaryText` counts new kinds ("1 status, 3 wells"); the note names kinds and counts wells past three.
- [ ] Step 2: Run. Expected: FAIL.
- [ ] Step 3: Implement to the mockups.
- [ ] Step 4: `npx vitest run`, `npx tsc -b` (then `git checkout react/tsconfig.tsbuildinfo`), `npx vite build`. Expected: all pass. Look at the dialog and the note in a screenshot against the mockups.
- [ ] Step 5: Commit `feat: the Access dialog offers the five new ways, with a search for single wells`.

### Task 4: guide, designs, whole suite

- [ ] Step 1: `docs/operations/first-run.md` step 29 (limit a user by status and by two named wells; sign in as them; change a well's status and see it leave); the stage 26 design "As built"; parent design open items (stage 5's left-out line).
- [ ] Step 2: `dotnet test` alone; app tests; `has-pending-model-changes`. Self-review; ledger.
- [ ] Step 3: Commit `docs: guide step 29, and stage 26 as built`.

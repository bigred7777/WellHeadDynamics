# Stage 33: The Today Page Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The tenant's home page shows what needs a look this morning in six cards, for the wells the person may see, with three limits a tenant keeps.

**Architecture:** One app service, `TodayAppService`, answers `GET /api/app/today`. Three cards (Under target, Pumping units due, Failed again) are made from the rows of the report they lead to, run through the existing `ReportRunner` for the current user, so they agree with the report by construction. Three (Down now, No gauge yesterday, Well tests overdue) have lean queries of their own, because their reports read more than a morning page should; tests hold them to their reports' numbers. Limits are three tenant settings. The web page replaces `Home` for tenants.

**Tech Stack:** ABP 11.0.1 app services and settings, EF Core queries through repositories, xUnit + Shouldly, React 19 + TanStack Query/Router, Vitest + msw.

**Spec:** `docs/superpowers/specs/2026-12-23-wellstrap-stage-33-today-design.md`. Mockups: `docs/mockups/stage-33/`.

## Global Constraints

- "Today", "yesterday" and "now" are the tenant's, from `TenantClock`.
- Exactly at a limit is not over: down strictly longer than N days; last test strictly more than N days ago; strictly more than N percent under.
- Limits: days down 7 (1–365), days between tests 90 (1–730), percent under target 20 (1–100). Fixed: 7 days for Under target, 30 and 90 days for Failed again.
- A card is present when the person holds its permission: Wells for Down now, Pumping units due, Failed again; Gauging for No gauge yesterday and Well tests overdue; Production for Under target. Present with nothing in it reads "Nothing to show."
- Every count is over the wells (and batteries) the person may see, by `AccessScope`.
- At most five lines per card; the count is of everything.
- No schema change.
- Every new app-service method listed or walked in `EveryServiceMethodTests`; every route pinned in `ApiRoutesTests`.
- `git checkout react/tsconfig.tsbuildinfo` after `npx tsc -b`. Never run a test filter that takes in the demo-load tests by accident (use `FullyQualifiedName~`).
- Ask before pushing or opening a pull request.

## Review Focus

1. A well down exactly N days (to the hour) is not marked; one hour more is.
2. A tank first gauged today, or never gauged, is not "no gauge yesterday"; a tank made inactive is not chased.
3. A producing well with two completions, one tested last week: not overdue.
4. A week with no allocation yet: Under target is empty, not every well at 100% under.
5. A person with Wells but neither Gauging nor Production gets three cards, and the well count is theirs.

---

### Task 1: The limits

**Files:**
- Create: `Application.Contracts/Today/TodayDtos.cs`, `ITodayAppService.cs`, `Application/Today/TodayAppService.cs`, `Domain/Today/TodayLimits.cs`
- Modify: `Domain/Settings/WellStrapSettings.cs`, `WellStrapSettingDefinitionProvider.cs`, `Domain.Shared` error codes and `en.json`, `test/…Host.Tests/ApiRoutesTests.cs`, `test/…Tenancy.Tests/Access/EveryServiceMethodTests.cs`
- Test: `test/…Tenancy.Tests/Today/TodayLimitsTests.cs`

**Interfaces:**
- Produces: `record TodayLimits(int DaysDown, int DaysBetweenTests, int PercentUnderTarget)` with `static TodayLimits Default => new(7, 90, 20)`; `class TodayLimitsReader : ITransientDependency { Task<TodayLimits> GetAsync(); Task SetAsync(TodayLimits); }` (tenant settings `WellStrap.Today.DaysDown`, `.DaysBetweenTests`, `.PercentUnderTarget`).
- `TodayLimitsDto { int DaysDown; int DaysBetweenTests; int PercentUnderTarget }`; `ITodayAppService.GetLimitsAsync()` (`[Authorize]`), `UpdateLimitsAsync(TodayLimitsDto)` (`[Authorize(WellStrapPermissions.Setup)]`). Routes `GET /api/app/today/limits`, `PUT /api/app/today/limits`.
- Errors: `WellStrap:Today:LimitOutOfRange` with `Limit` (the label), `From`, `To`; `WellStrap:Today:TenantOnly` on the host side. Sentence: `{Limit} must be from {From} to {To}.`

- [ ] **Step 1: Failing tests.** Defaults for a new tenant; saved values read back, per tenant (another tenant keeps its own); each limit refused one below and one above its range and accepted at both ends; saving the defaults again reads as defaults; without Setup, update is refused and read is allowed; refused on the host side.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.Tenancy.Tests --filter "FullyQualifiedName~TodayLimits"` — Expected: does not compile.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the filter, `--filter "FullyQualifiedName~EveryServiceMethod"`, and Host `--filter "FullyQualifiedName~ApiRoutes"` — Expected: pass.
- [ ] **Step 5: Commit** `Stage 33: the three limits behind Today`

### Task 2: The page's answer, and the three cards made from their reports

**Files:**
- Modify: `TodayDtos.cs`, `ITodayAppService.cs`, `TodayAppService.cs`
- Create: `Application/Today/TodayCards.cs` (the card builders)
- Test: `test/…Tenancy.Tests/Today/TodayReportCardsTests.cs`, `TodayAccessTests.cs`

**Interfaces:**
- Consumes: `ReportRunner.RowsAsync(RunReportDto)`, `TodayLimitsReader`, `AccessScope`, `TenantClock`.
- Produces: `ITodayAppService.GetAsync()` (`[Authorize]`, tenant only) → `TodayDto { DateOnly Date; string WorkedOutAtText; int Wells; int Things; TodayLimitsDto Limits; List<TodayCardDto> Cards }`; `TodayCardDto { string Key; int Count; List<TodayLineDto> Lines; DateOnly? From; DateOnly? To }`; `TodayLineDto { Guid? WellId; Guid? BatteryId; string Name; string? What; string Detail; bool Marked }`. Card keys, in page order: `down-now`, `no-gauge`, `tests-overdue`, `under-target`, `units-due`, `failed-again`. `Wells` is the number of wells the person may see that are not plugged or otherwise gone today, as the Well list report counts them (`context.Wells` for today).
- `under-target`: report `production-against-target`, option gross, From yesterday−6, To yesterday; a row counts when `oilTarget > 0` and `Math.Round((oilTarget − oil) / oilTarget × 100) > limit`; Detail `"{oil} of {target} bbl · {pct}% under"` with whole barrels; most under first, then name.
- `units-due`: report `pumping-units-due`, To today; every row; Detail `"due {MMM d} · {n} days over"` (`"due today"` at 0, `"1 day over"`); report order.
- `failed-again`: report `failure-frequency`, From today−29, To today; rows carrying the report's note; What `"{what failed}, {cause}"` lower-cased after the first word, omitting an empty side; Detail `"{n} days after the one before"`; latest failure first.

- [ ] **Step 1: Failing tests.** For each of the three cards: what counts and what does not, at the edge (20% under exactly is not counted, 21% is; a target of zero is not; a week with no allocation gives an empty card; due today counts, due tomorrow does not; a failure 31 days ago does not count, one 30 days ago with one 89 days before does, 90 does not); five lines and the full count with seven; order. Each card's count equals the number of qualifying rows of its report run with the same dates by the same user. Permissions: without Production there is no `under-target`; without Wells none of the three; a host-side call is refused. `TodayAccessTests.Today_counts_only_the_wells_the_user_can_see`: a user limited to one route gets only that route's lines in every card and `Wells` for that route; a user limited to nothing gets every card present with 0 and `Wells` 0.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~Tenancy.Today"` — Expected: does not compile.
- [ ] **Step 3: Implement.** A card whose permission is missing is left out without asking the runner. `EveryServiceMethodTests`: `["ITodayAppService.GetAsync"] = "TodayAccessTests.Today_counts_only_the_wells_the_user_can_see"`-style entry, as the aggregates are named there, or the open list with that reason if the guard has no such form.
- [ ] **Step 4: Run** the filter and `EveryServiceMethod`, Host `ApiRoutes` — Expected: pass.
- [ ] **Step 5: Commit** `Stage 33: Today's answer, and three cards from their reports`

### Task 3: The three cards with rules of their own

**Files:**
- Modify: `TodayCards.cs`, `TodayAppService.cs`
- Test: `test/…Tenancy.Tests/Today/TodayOwnCardsTests.cs`

**Interfaces:**
- `down-now`: open down times on the person's wells (the events list's rule); What = the reason's name; Detail `"{d:0.0} days"`; Marked when hours down > limit × 24; longest first. Count agrees with `IWellEventsAppService.GetListAsync(...).DownNowCount` for the same user.
- `no-gauge`: for each active tank and meter on the person's batteries: has an entry dated before yesterday or on it (in use), and none dated yesterday. One line per battery: Name = battery, What = the items' names in tank-then-meter, name order, Detail `"2 tanks"`, `"1 meter"`, `"1 tank, 1 meter"`. Count = items. Most missing first, then battery name. Queries by date and distinct id only; no full history is loaded. Count agrees with the number of rows of `missing-gauges` run for yesterday alone.
- `tests-overdue`: wells whose status today is of a producing class (as `ReportWorld` says a completion is producing); last test = latest `WellTest.Date` over the well's completions, found by a grouped query; overdue when none, or `today.DayNumber − last.DayNumber > limit`. Detail `"never tested"` or `"{n} days"`. Never tested first (by name), then longest.

- [ ] **Step 1: Failing tests.** Down now: marked at limit × 24 h + 1 h and not at exactly limit × 24 h (a clock fixed by the test base, or times set from `TenantClock`); a well back on is not there; order; agreement with the events list. No gauge: a tank gauged the day before and not yesterday counts; first gauged today does not; never gauged does not; inactive does not; a meter the same; two tanks and a meter on one battery make one line "Tank 1, Tank 2, Sales meter · 2 tanks, 1 meter" and count 3; agreement with the report; the tenant's zone decides yesterday (a tenant far east and one far west, same instant). Tests overdue: tested limit days ago is not overdue, limit + 1 is; never tested is; a shut-in well is not; two completions, one tested last week, is not; the saved limit is used. Without Gauging both cards are absent.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~TodayOwnCards"` — Expected: FAIL (cards missing).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `--filter "FullyQualifiedName~Tenancy.Today"` — Expected: pass.
- [ ] **Step 5: Commit** `Stage 33: down now, no gauge yesterday, well tests overdue`

### Task 4: The web page

**Files:**
- Create: `react/src/features/today/api.ts`, `TodayPage.tsx`, `TodayPage.test.tsx`, `testData.ts`; `react/src/features/setup/TodayLimitsPage.tsx`, `TodayLimitsPage.test.tsx`
- Modify: `react/src/routes/Home.tsx` (tenants get `TodayPage`; the host side and someone with no cards keep the welcome), `routes/router.tsx` (`/setup/today-limits`), the top bar's nav items (Today first, for tenants), `features/setup/SetupLayout.tsx` ("Today's limits" after "Time zone"), their tests

**Interfaces:**
- Consumes: `GET /api/app/today`, `GET`/`PUT /api/app/today/limits`.
- Card titles and sentences, exact: Down now — "Wells that are down, longest first."; No gauge yesterday — "Tanks and meters in use with no entry for {MMM d}."; Well tests overdue — "Producing wells not tested in {n} days, or never."; Under target — "Oil over the last seven days more than {n}% below target."; Pumping units due — "Units due an inspection, most overdue first."; Failed again — "Wells that failed in the last 30 days within 90 days of the time before." The mark reads "over {n} days". Head line: "{weekday}, {month} {d}, {yyyy} · worked out at {time} · {things} things across {wells} wells" ("1 thing", "1 well").
- Links: a line with a well opens `/wells/{id}`; a gauge line opens gauging for that battery and yesterday; "See all events" → the events page; the others → `/reports/{key}` with `from`, `to`, `option` and `run=1` as the report page already reads them.

- [ ] **Step 1: Failing tests.** The six cards with counts, lines, marks and "and 1 more"; an empty card says "Nothing to show." and has no link; only the cards sent are drawn; each link's address; the head line in singular and plural; the host side and a tenant user with no cards see the welcome; the nav has Today first for a tenant and not on the host side. Limits page: shows the three, saves them, shows the refusal sentence from the server, "Back to 7, 90 and 20" saves the defaults; without Setup the tab is absent.
- [ ] **Step 2: Run** `npx vitest run src/features/today src/features/setup/TodayLimitsPage.test.tsx src/routes` — Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `npx vitest run`, `npx tsc -b` — Expected: pass, clean.
- [ ] **Step 5: Commit** `Stage 33: the Today page and its limits`

### Task 5: Demo data, the guide, and the whole thing looked at

**Files:**
- Modify: demo data so every card has something (the demo already has six wells down and failures; it needs a tank or meter with no entry yesterday, producing wells with old or no tests, a well under target last week, a unit due — add only what the load test shows missing), `docs/operations/first-run.md` (step 32), `README.md` if it describes the home page
- Test: additions to the existing demo-load test class (one more assertion block, not a new load)

- [ ] **Step 1: Failing test** in the demo-load class: after the load, Today for the tenant's administrator has all six cards and each count is at least 1.
- [ ] **Step 2: Run** that one test by full name — Expected: FAIL naming the empty cards.
- [ ] **Step 3: Implement** the smallest demo change that fills them.
- [ ] **Step 4:** Run that test (pass) and the Domain demo plan tests.
- [ ] **Step 5:** Look at Today (full, and with an empty card) and Today's limits in headless Chrome against the mockups; temporary `react/src/zz-shots.test.tsx`, deleted after.
- [ ] **Step 6:** Full `dotnet test` (nothing edited while it runs) and `npx vitest run` — Expected: six `Passed!` lines; all web tests pass.
- [ ] **Step 7: Commit** `Stage 33: the demo has something in every card; first-run step`

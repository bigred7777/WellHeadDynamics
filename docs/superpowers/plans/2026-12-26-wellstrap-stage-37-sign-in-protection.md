# Stage 37: Sign-in Protection — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task, inline. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Five wrong passwords lock an account for five minutes, an administrator can see and end a lock, the sign-in page gives nothing away, and one network address cannot try more than twenty times a minute.

**Architecture:** The lock stays the framework's own; the product pins its two numbers in a setting-definition provider and proves them over HTTP. A page model of the product's own replaces what the sign-in page says. A small app service lists and ends locks for the Users page. The limit by address is the rate limiter that ships with .NET, attached in the host to the two form posts.

**Tech Stack:** ABP 11 / .NET 11 (Identity, Account pages, `Microsoft.AspNetCore.RateLimiting`), React 19 + TanStack Query, xUnit + Shouldly, Vitest + msw.

**Spec:** `docs/superpowers/specs/2026-12-26-wellstrap-stage-37-sign-in-protection-design.md`

## Global Constraints

- 5 wrong passwords in a row lock an account for 5 minutes (`SignInLockConsts.MaxWrongTries = 5`, `LockSeconds = 300`); a right password before the fifth sets the count to nothing.
- The sign-in page says one sentence for a wrong password, an unknown name, a locked account and an inactive one: "That user name and password did not sign you in. After 5 wrong tries an account is locked for 5 minutes." The numbers come from the settings.
- Over the address limit: "Too many sign-in tries from here. Wait a minute and try again." and the try is not looked at.
- Setting `SignIn:TriesPerMinutePerAddress`: 20 unless set; 0 turns the limit off; anything else that is not a whole number of 0 or more is treated as 20 and logged once at start.
- No new permission: unlocking needs `AbpIdentity.Users.Update`. No new package. No schema change.
- A lock mark reads "Locked until 9:47 AM", by the tenant's clock in a tenant and the server's on the host side; on another day it carries the day ("Locked until Dec 27, 12:03 AM").
- Trusting a forwarded address is not turned on.
- No real agency, form, state or equipment maker is named. The old system is "research data" and nothing from it enters the repository.
- Tests first; a test that passes on first run is confirmed by breaking the code on purpose, or reported as not seen failing.
- Test filters use `FullyQualifiedName~`. No edits while the full suite runs.

## Review Focus

1. **Telling the cases apart**: the response to a wrong password, an unknown name, a locked account and an inactive account must be the same in status, in body (but for the form's token), and in the cookies set. (Task 2)
2. **A refused try must not count**: a try turned away by the address limit must leave the account's count of wrong tries where it was. (Task 4)
3. **Unlock across tenants**: a tenant's administrator giving the id of another tenant's account, or a host account, gets not found and changes nothing. (Task 3)
4. **The setting gone wrong**: empty, "abc", "-1", "2.5" must leave the site starting and the limit at 20; "0" must turn it off entirely. (Task 4)
5. **A lock that has run out**: an account whose time has passed shows no mark and signs in, without anyone unlocking it. (Tasks 1, 3)

---

### Task 1: The lock's numbers, set and proved

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Domain.Shared/Identity/SignInLockConsts.cs`
- Create: `src/WellheadDynamics.WellStrap.Domain/Identity/SignInLockSettingDefinitionProvider.cs`
- Test: `test/WellheadDynamics.WellStrap.HttpApi.Host.Tests/SignInLockTests.cs`

**Interfaces:**
- Produces: `SignInLockConsts { MaxWrongTries = 5, LockSeconds = 300 }`; the framework's three lockout settings given those defaults (allowed for new users: true).

- [ ] **Step 1: Write the failing tests** (over HTTP against the sign-in page, as `ForgottenPasswordTests` posts it; time moved with the test clock):
  - the settings read 5, 300 and true in a tenant and on the host side;
  - 4 wrong passwords then the right one signs in (redirect), and 4 more wrong after that still do not lock (the count was set back);
  - 5 wrong lock: the right password then does not sign in; 4 minutes 59 seconds later still not; at 5 minutes it does;
  - a lock in one tenant leaves the same user name in another tenant free;
  - an account with "lockout enabled" unticked never locks;
  - asking for a reset link and setting a new password works while locked, and the new password signs in at once.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.HttpApi.Host.Tests --filter "FullyQualifiedName~SignInLock"`. Expected: the settings test fails to compile (no consts); the behavior tests may already pass on the framework's defaults: break each by setting the default to 3 for one run, and record it.
- [ ] **Step 3: Implement** the consts and the provider.
- [ ] **Step 4: Run.** Expected: pass. **Step 5: Commit** "Stage 37: five wrong passwords lock an account for five minutes".

### Task 2: What the sign-in page says

**Files:**
- Create: `src/WellheadDynamics.WellStrap.HttpApi.Host/Pages/Account/Login.cshtml.cs` (`WellStrapLoginModel : LoginModel`)
- Modify: `Pages/Account/Login.cshtml` (its model), `Domain.Shared/Localization/WellStrap/en.json`
- Test: `test/WellheadDynamics.WellStrap.HttpApi.Host.Tests/SignInSaysNothingTests.cs`

**Interfaces:**
- Consumes: `SignInLockConsts`, the framework's lockout settings.
- Produces: text key `SignIn:Refused` = "That user name and password did not sign you in. After {0} wrong tries an account is locked for {1} minutes."

- [ ] **Step 1: Write the failing tests:** for a wrong password, an unknown name, a locked account (after 5 wrong) and an inactive account, the answer has the same status, the same `Set-Cookie` names, and the same body once the form's token and the typed user name are taken out; the body holds the sentence with 5 and 5 exactly once, and none of the framework's own phrases ("locked out", "not active", "Invalid username"); the user name typed is kept and the password is not; with the two settings changed for a tenant (3 and 600) the sentence says 3 and 10; a right password still signs in and shows no sentence.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~SignInSaysNothing"`. Expected: fail (the framework's messages differ by case).
- [ ] **Step 3: Implement.** The model lets the framework decide, then replaces whatever refusal it raised with the one sentence; a result that is not a refusal passes through untouched.
- [ ] **Step 4: Run** this and `AccountPages`, `ForgottenPassword`, `TenantResolution`, `SignInLock`. Expected: pass.
- [ ] **Step 5: Commit** "Stage 37: the sign-in page says one thing when it refuses".

### Task 3: Seeing and ending a lock

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Application.Contracts/Identity/IUserLocksAppService.cs`, `UserLockDto.cs`
- Create: `src/WellheadDynamics.WellStrap.Application/Identity/UserLocksAppService.cs`
- Modify: `ApiRoutesTests.cs`, `EveryServiceMethodTests.cs`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/Identity/UserLocksAppServiceTests.cs`

**Interfaces:**
- Produces:
  - `UserLockDto { Guid UserId, string UntilText }`
  - `IUserLocksAppService.GetListAsync() : List<UserLockDto>` (accounts of the current tenant, or of the host, locked at this moment; needs `AbpIdentity.Users`)
  - `IUserLocksAppService.UnlockAsync(Guid id)` (needs `AbpIdentity.Users.Update`)
  - Routes `GET /api/app/user-locks`, `POST /api/app/user-locks/{id}/unlock`.

- [ ] **Step 1: Write the failing tests:** a locked account is listed with "Locked until 9:47 AM" by the tenant's zone, and with the day when the lock ends on another day; one whose time has passed, and one never locked, are not listed; another tenant's locked account is not listed, nor a host account in a tenant; unlocking ends the lock and sets the count of wrong tries to nothing, and leaves the password hash, the active flag and the roles as they were; unlocking an account not locked does nothing and does not fail; unlocking another tenant's account or an unknown id is not found and changes nothing; without `Users` the list is refused and without `Users.Update` unlocking is; on the host side it works for host accounts by the server's zone.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~UserLocks"`. Expected: does not compile.
- [ ] **Step 3: Implement** with the framework's user manager (end date set to nothing, count reset).
- [ ] **Step 4: Run**, add the two routes and the service to the two guard tests (open: it takes an account's id, never a well's), run those. Expected: pass.
- [ ] **Step 5: Commit** "Stage 37: a lock can be seen and ended".

### Task 4: Twenty tries a minute from one address

**Files:**
- Create: `src/WellheadDynamics.WellStrap.HttpApi.Host/SignIn/SignInTries.cs` (the setting, read and checked), `SignInTriesLimiter.cs` (the limiter and what it answers)
- Modify: `WellStrapHttpApiHostModule.cs`, `Pages/Account/Login.cshtml`, `ForgotPassword.cshtml` (to show the sentence), `TestSettings.cs`
- Test: `test/WellheadDynamics.WellStrap.HttpApi.Host.Tests/SignInTriesTests.cs`

**Interfaces:**
- Produces: `SignInTries.PerMinute(IConfiguration) : (int Limit, string? Problem)`: 20 when unset or wrong (with the problem in words), 0 for off; `SignInTries.SettingName = "SignIn:TriesPerMinutePerAddress"`; `SignInTries.Counted(HttpRequest) : bool` (a POST to `/Account/Login` or `/Account/ForgotPassword`, any letter case, with or without a trailing slash).

- [ ] **Step 1: Write the failing tests:**
  - `PerMinute`: unset → 20; "20" → 20; "0" → 0; "5" → 5; "", "abc", "-1", "2.5" → 20 each with a problem;
  - `Counted`: the two posts yes; a GET of either, a POST elsewhere, and the API no;
  - over HTTP with the limit at 3 and requests given an address by a test-only start-up filter: the 4th post inside a minute from one address gets the wait sentence and the form again; a different address is not affected; a minute later the first address may try again; sign-in and reset-link posts are counted together; looking at the pages is not counted;
  - a refused try with the right password does not sign in, and a refused try with a wrong one leaves the account's count where it was (read from the account);
  - at 0 a hundred posts are all looked at;
  - the log has one line at start saying the limit and one line for a refusal naming the address.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~SignInTries"`. Expected: does not compile.
- [ ] **Step 3: Implement.** A fixed window of one minute per address, kept in memory; a request without an address shares one key. The refusal re-shows the page with the sentence rather than a bare error.
- [ ] **Step 4: Run** this and every `Account`, `ForgottenPassword`, `SignIn` test. Expected: pass.
- [ ] **Step 5: Commit** "Stage 37: twenty sign-in tries a minute from one address".

### Task 5: The Users page

**Files:**
- Modify: `react/src/features/users/api.ts`, `UsersPage.tsx`, `UsersPage.test.tsx`

**Interfaces:**
- Consumes: the two routes of Task 3.
- Produces: `useUserLocks()`, `useUnlockUser()`.

- [ ] **Step 1: Write the failing tests:** a locked account's row shows "Locked until 9:47 AM" beside Active and an **Unlock** button for someone with `AbpIdentity.Users.Update`; other rows show neither; without that permission the mark shows and the button does not; pressing Unlock posts to that account's address and the mark and button go when the list is read again; a refusal shows its sentence; the locks request failing does not hide the list of users.
- [ ] **Step 2: Run** `npx vitest run src/features/users`. Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** those, then `npx vitest run` and `npx tsc -b` (restore `tsconfig.tsbuildinfo`). Expected: pass, clean.
- [ ] **Step 5: Commit** "Stage 37: Users shows a lock and can end it".

### Task 6: Guides, a look, and the whole suite

**Files:**
- Modify: `docs/operations/first-run.md` (step 36), `deploying-to-shared-hosting.md` (the address check, the setting, the demo account), `production-settings.md`, `readiness-review.md` (row 15)

- [ ] **Step 1:** Write the guide parts.
- [ ] **Step 2:** Render Users with a locked account to a picture and compare with the mockup; fetch the sign-in page after a refusal from a test and look at its HTML.
- [ ] **Step 3:** Self-review of the whole diff against the spec and the Review Focus list; fix what is found, each fix with a test seen failing.
- [ ] **Step 4:** Full `dotnet test` in the background, nothing edited while it runs; web suite.
- [ ] **Step 5:** Commit. Report every ruling, deferred minor and unproved item. Halt and ask before pushing the build and opening the pull request.

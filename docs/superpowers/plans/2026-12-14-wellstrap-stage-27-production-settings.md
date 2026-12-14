# Stage 27: settings for running in production — implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The site and the upgrade command start in Production from secrets supplied from outside, and refuse to start on a missing one or one from the public repository.

**Architecture:** One class in the Domain project (`ProductionSettings`) knows the secret settings and the fingerprints of their repository values; the site and the upgrade command call it before anything else. A certificate loader in the host finds the sign-in certificate by thumbprint or by path.

**Tech stack:** ABP 11, ASP.NET Core 11, OpenIddict, Serilog, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-14-wellstrap-stage-27-production-settings-design.md`

## Global constraints

- Outside Production nothing changes: development runs from the repository's values with no setup; the existing suite passes unchanged.
- No message, log line or test name contains a secret's value. Known values are held as SHA-256 fingerprints.
- Setting names: `ConnectionStrings:Default`, `StringEncryption:DefaultPassPhrase`, `AuthServer:CertificateThumbprint`, `AuthServer:CertificatePath`, `AuthServer:CertificatePassPhrase`, `App:SelfUrl`, `AuthServer:Authority`, `Seed:AdminPassword`, `App:Swagger`.
- No migration; no screens; no mockups. The research data is not named.

## Review focus

1. A setting present but blank (spaces) counts as missing. → Task 1.
2. The repository value with different surrounding spaces or letter case in a connection string keyword is still caught. → Task 1 (trim; connection strings compared after normalising).
3. `ASPNETCORE_ENVIRONMENT` unset on a server means Production to ASP.NET Core; the check must run then. → Task 1 (environment name read from the host, not from a variable).
4. A thumbprint pasted with spaces or in lower case still finds the certificate. → Task 2.
5. The upgrade command run again later without `Seed:AdminPassword`, when the administrator already exists. → Task 3 (still required in Production; decision recorded, said in the guide).

---

### Task 1: the check

**Files:** Create `src/WellheadDynamics.WellStrap.Domain/Settings/ProductionSettings.cs`; Test `test/WellheadDynamics.WellStrap.Domain.Tests/Settings/ProductionSettingsTests.cs`.

**Interfaces:** Produces
- `enum SettingsFor { Site, UpgradeCommand }`
- `static IReadOnlyList<string> ProductionSettings.Problems(IConfiguration configuration, string environmentName, SettingsFor what)`
- `static void ProductionSettings.ThrowIfAny(IConfiguration, string environmentName, SettingsFor)` → `InvalidOperationException` whose message lists every sentence.
- `static bool ProductionSettings.IsKnown(string setting, string? value)`.

- [ ] Step 1: Tests: empty for "Development"; in "Production" one sentence per missing/blank/known value for each of the settings the spec lists, for Site and for UpgradeCommand; localhost addresses caught; a good set gives none; no sentence contains any supplied value; the repository's own `appsettings.json` files, read from disk, are caught for every secret (so the fingerprints cannot drift from the files).
- [ ] Step 2: Run. Expected: FAIL to compile.
- [ ] Step 3: Implement.
- [ ] Step 4: Run. Expected: PASS.
- [ ] Step 5: Commit `feat: a check that refuses known or missing secrets in production`.

### Task 2: the site — certificate, Swagger, logs

**Files:** Create `src/.../HttpApi.Host/Security/SignInCertificate.cs`; Modify `Program.cs`, `WellStrapHttpApiHostModule.cs`, `appsettings.json` (daily log file, 14 kept), `*.csproj` (publish order); Test `test/.../HttpApi.Host.Tests/{SignInCertificateTests.cs, ProductionStartTests.cs}`.

**Interfaces:** Consumes Task 1. Produces `SignInCertificate.Load(IConfiguration, string contentRoot, DateTimeOffset now, Func<string, X509Certificate2?>? fromStore = null) : X509Certificate2` (throws `InvalidOperationException` with a plain sentence).

- [ ] Step 1: Tests: loads by path with passphrase; default path `openiddict.pfx` under the content root; thumbprint wins over path, found through the store seam, with spaces and lower case; missing file, wrong passphrase, no private key, expired, thumbprint not found — each its own sentence, none showing the passphrase. Swagger: 200 in the test host as Development; 404 as Production; 200 as Production with `App:Swagger=true`. PII: off outside development whatever the file says.
- [ ] Step 2: Run. Expected: FAIL.
- [ ] Step 3: Implement; call `ProductionSettings.ThrowIfAny(..., Site)` first in `Program.cs` and log the sentences at fatal.
- [ ] Step 4: Run all of `HttpApi.Host.Tests`. Expected: PASS, existing 52 unchanged.
- [ ] Step 5: Publish twice from a folder holding an earlier build; expected: both succeed. Start the published site as Production: with nothing supplied; with the repository's values; with good values on a file database. Record what each printed.
- [ ] Step 6: Commit `feat: the site runs in production from a supplied certificate and settings`.

### Task 3: the upgrade command — the first administrator

**Files:** Modify `src/.../Domain/Data/WellStrapDbMigrationService.cs`, `src/.../DbMigrator/{Program.cs, DbMigratorHostedService.cs}`; Test `test/.../Tenancy.Tests/Tenants/AdminPasswordTests.cs`, `Domain.Tests` (Task 1's file).

**Interfaces:** Consumes Task 1. Produces `AdminPassword.For(IConfiguration, string environmentName) : string`.

- [ ] Step 1: Tests: development with no setting → the default; with a setting → that; Production with none or the default → refused by the check; seeding with a chosen password lets the administrator sign in with it and not with the default; seeding again with a different value does not change it.
- [ ] Step 2: Run. Expected: FAIL.
- [ ] Step 3: Implement; the command calls `ThrowIfAny(..., UpgradeCommand)` first; daily log file there too.
- [ ] Step 4: Run. Expected: PASS.
- [ ] Step 5: Commit `feat: the first administrator's password is chosen when upgrading in production`.

### Task 4: the guide, designs, whole suite

- [ ] Step 1: `docs/operations/production-settings.md`; README's certificate paragraph replaced by a pointer; `first-run.md` secrets section points to it; `readiness-review.md` marks the gaps closed; the stage 27 design "As built"; parent design stage row.
- [ ] Step 2: `dotnet test` alone; app tests untouched (no React change) — run `npx vitest run` once anyway; `has-pending-model-changes`.
- [ ] Step 3: Self-review; ledger. Commit `docs: production settings, and stage 27 as built`.

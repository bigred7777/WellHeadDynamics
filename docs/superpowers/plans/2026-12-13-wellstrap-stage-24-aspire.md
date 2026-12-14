# Stage 24: starting the product with Aspire — implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** One `dotnet run` starts the API host and the React watcher under an Aspire dashboard, with the migrator one click away, and the product runs exactly as before without Aspire.

**Architecture:** An AppHost project names three resources and holds no settings of the product's. A ServiceDefaults project, referenced by the API host, adds OpenTelemetry only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set.

**Tech stack:** Aspire 17.0.1 (`Aspire.Hosting.AppHost`, `Aspire.Hosting.Dotnet`, `Aspire.Hosting.JavaScript`; plain `Microsoft.NET.Sdk` project, not the obsolete AppHost SDK), OpenTelemetry for .NET, .NET 11, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-13-wellstrap-stage-24-aspire-design.md`

## Global constraints

- The API host's addresses, launch profile, sign-in settings, health checks and settings files do not change.
- The AppHost holds no connection string and no secret.
- The migrator never starts by itself and the API does not wait on it.
- With no telemetry address configured, no exporter is registered.
- No Docker, no container, no new service. No migration. No mockups.
- The research data is not named anywhere.

## Review focus

1. `OTEL_EXPORTER_OTLP_ENDPOINT` set to an empty or blank string counts as not set. → Task 1 test.
2. The host started the ordinary way (no Aspire) still writes its console and file logs as before. → Task 1: existing host tests + a run by hand.
3. The AppHost run from a folder other than its own still finds the projects and `react/`. → Task 2 test (paths resolve from the AppHost's own directory, and exist).
4. `npm` dependencies not installed: the `react` resource fails by itself and the API still starts. → Task 2, by hand, recorded.
5. The dashboard's start button on `migrator` runs it once and it exits. → cannot be run here without SQL Server; guide step for the owner, said plainly.

---

### Task 1: service defaults, off unless asked

**Files:** Create `src/WellheadDynamics.WellStrap.ServiceDefaults/{WellheadDynamics.WellStrap.ServiceDefaults.csproj, Telemetry.cs}`; Modify `src/WellheadDynamics.WellStrap.HttpApi.Host/{*.csproj, Program.cs}`, `WellheadDynamics.WellStrap.slnx`; Test `test/WellheadDynamics.WellStrap.HttpApi.Host.Tests/TelemetryTests.cs`.

**Interfaces:** Produces `Telemetry.Endpoint(IConfiguration) : string?` (null when unset or blank), `Telemetry.AddWellStrapTelemetry(this IHostApplicationBuilder) : bool` (true when it added anything), service name `wellstrap-api`.

- [ ] Step 1: Tests: `Endpoint` is null for missing, empty and blank, and the value otherwise; a builder with no address gets no `TracerProvider`/`MeterProvider` registered and `AddWellStrapTelemetry` returns false; with an address both are registered.
- [ ] Step 2: Run. Expected: FAIL to compile.
- [ ] Step 3: Implement: traces (ASP.NET Core, HttpClient, SqlClient or EF Core), metrics (ASP.NET Core, HttpClient, runtime), OTLP exporter; in `Program.cs` call it after `CreateBuilder`, and when it returned true have Serilog also write to providers and add the OpenTelemetry logging provider.
- [ ] Step 4: Run the new tests and all of `HttpApi.Host.Tests`. Expected: PASS, 45 existing unchanged.
- [ ] Step 5: Commit `feat: service defaults that send telemetry only where Aspire asks for it`.

### Task 2: the AppHost

**Files:** Create `src/WellheadDynamics.WellStrap.AppHost/{WellheadDynamics.WellStrap.AppHost.csproj, Program.cs, AppModel.cs, Properties/launchSettings.json}`, `test/WellheadDynamics.WellStrap.AppHost.Tests/{*.csproj, AppModelTests.cs}`; Modify `WellheadDynamics.WellStrap.slnx`.

**Interfaces:** Produces `AppModel.Add(IDistributedApplicationBuilder builder, string repositoryRoot)` adding resources named `api`, `react`, `migrator`; `AppModel.RepositoryRoot(string appHostDirectory) : string`.

- [ ] Step 1: Tests: the model has exactly `api`, `react`, `migrator`; `migrator` is marked explicit-start; `api` has no wait on `migrator`; `api` has an HTTP health check on `/health-status`; every project path and the `react` folder exist under `RepositoryRoot`; `RepositoryRoot` is right whatever the current directory is.
- [ ] Step 2: Run. Expected: FAIL to compile.
- [ ] Step 3: Implement with `AddDotnetProject`, `AddJavaScriptApp(..., "dev")`, `WithExplicitStart()`, `WithHttpHealthCheck("/health-status")`; `api` uses the host's own launch profile so it stays on `https://localhost:44355`.
- [ ] Step 4: Run the tests. Expected: PASS.
- [ ] Step 5: By hand: start the AppHost here; record what the dashboard's resource list shows for each of the three (states), that `migrator` has not started, that the host's traces arrive, and what happens with `react` when `node_modules` is missing. Stop only the processes started.
- [ ] Step 6: Commit `feat: an Aspire AppHost that starts the API and the React watcher`.

### Task 3: guide, designs, whole suite

**Files:** Modify `docs/operations/first-run.md` (new section "Starting with Aspire": the one command, what each resource is, the migrator's start button and the backup warning, how to stop, that the old way is unchanged), the stage 24 design ("As built": what was run here and what only the owner can run), the parent design (stage row), `README.md` if it lists how to start.

- [ ] Step 1: Docs as listed.
- [ ] Step 2: `dotnet test` alone; `dotnet build` of the solution with no new warnings from the new projects; `has-pending-model-changes` reports none.
- [ ] Step 3: Self-review; ledger.
- [ ] Step 4: Commit `docs: starting with Aspire, and stage 24 as built`.

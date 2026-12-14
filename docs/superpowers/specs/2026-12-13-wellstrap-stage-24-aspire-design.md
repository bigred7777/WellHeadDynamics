# WellStrap stage 24: starting the product with Aspire

Parent design: `2026-12-07-wellstrap-design.md`.

## 1. Why

The owner asked for Aspire. Today a developer starts three things by hand:
the migrator when the schema has changed, the API host, and the React
watcher that rebuilds the app into the host's `wwwroot`. Aspire gives one
command that starts them together, and a dashboard with each one's logs,
traces, metrics and health.

## 2. Goals, and what this is not

- `dotnet run` in one project starts the API host and the React watcher,
  shows the migrator ready to be started, and opens a dashboard.
- The API host's logs, traces and metrics show in that dashboard.
- Starting the product without Aspire works exactly as it does today:
  same commands, same addresses, same settings files.
- Not in this stage: deploying with Aspire; containers (SQL Server stays
  the owner's own); Redis or any new service; anything a user of the
  product sees.
- It would be a failure if telemetry left the machine without anyone
  asking for it, if the product needed Aspire or Docker to run, or if
  starting Aspire changed a database without the developer choosing to.

## 3. What was found

- ABP's own Aspire integration belongs to its paid microservice template.
  On the free tier it is added by hand: an AppHost project and a
  ServiceDefaults project.
- The current Aspire is 17.0.1 and it builds against .NET 11. Its older
  project form (`Aspire.AppHost.Sdk`) is marked obsolete; the current form
  is an ordinary project with the `Aspire.Hosting.AppHost` and
  `Aspire.Hosting.Dotnet` packages and `AddDotnetProject(name, path)`.
- A throwaway AppHost outside the repository, pointed at the real host,
  migrator and React folder, built and started here, and its dashboard
  answered. So the AppHost can be run and looked at from the build
  session, though not against SQL Server.
- The React `dev` script is `vite build --watch`: it has no address of its
  own; the API host serves what it builds.
- The API host already has a health address, `/health-status`, and logs
  through Serilog, which replaces the ordinary logging providers.

## 4. Approaches

- *AppHost starts the projects as they are; they keep their own settings
  (picked).* The host and migrator read their own `appsettings.json` as
  today. The AppHost never holds a connection string. Nothing about
  running without Aspire changes.
- *AppHost owns the connection string and hands it to the projects.* The
  usual Aspire shape, and the way to a SQL Server container later. It
  means a second place the connection string lives, and a secret in the
  AppHost's settings. Left for when containers are wanted.
- *AppHost starts SQL Server in a container.* Needs Docker; the owner has
  a SQL Server already. Not now.

## 5. The design

Two new projects under `src/`, both in the solution:

- **`WellheadDynamics.WellStrap.AppHost`** — the thing you run. It names
  three resources:
  - `api`: the API host project, on its usual address
    (`https://localhost:44355`), with its health read from
    `/health-status`.
  - `react`: `npm run dev` in `react/`.
  - `migrator`: the DbMigrator project, **not started by itself**. It sits
    in the dashboard with a start button.
- **`WellheadDynamics.WellStrap.ServiceDefaults`** — referenced by the API
  host. It adds OpenTelemetry for logs, traces (incoming requests, outgoing
  HTTP, database commands) and metrics, and sends them only to the address
  in `OTEL_EXPORTER_OTLP_ENDPOINT`. Aspire sets that when it starts the
  host. When it is not set, nothing is added and nothing is sent.

**A change from what was first proposed: the migrator does not run by
itself.** The first proposal was "migrator, then the API". Starting the
AppHost would then apply any waiting migration to whatever database the
settings name, every time, with no backup taken — and the guide tells the
owner to back up before the stage 20 migration. So the migrator is one
click in the dashboard, not automatic, and the API does not wait for it.

Logs: Serilog stays as it is. When the telemetry address is set, the host
also passes its log events to the telemetry exporter so they show as
structured logs in the dashboard; the console and file logs are unchanged.

The API host's health checks, addresses, sign-in settings and launch
profile are not changed. No health address is added.

## 6. Testing

- The AppHost's resources: a test builds the application model and
  requires `api` (with its health address), `react`, and `migrator`
  marked not to start by itself, and that `api` does not wait on
  `migrator`.
- Telemetry off by default: with no telemetry address in configuration,
  the service defaults register no exporter; with one, they do.
- The existing host tests pass unchanged, which is the proof that the host
  runs the same without Aspire.
- By hand, here: start the AppHost, see the dashboard answer and the three
  resources in their expected states, and see the host's traces arrive.
  There is no SQL Server here, so the host's database health will read
  unhealthy; that is expected and will be said.
- By the owner, on their machine: the guide's new section, against SQL
  Server.

## 7. Left to the builder

- The exact OpenTelemetry packages and versions.
- Whether the AppHost test uses Aspire's testing package or builds the
  model directly.
- The wording of the guide section.

## 8. No screens

The dashboard is Aspire's own and nothing in the product changes, so this
stage has no mockups.

## 9. As built

Aspire 17.0.1; OpenTelemetry 1.21.0.

Found while building, and what was done:

- **Aspire puts itself in front of a project by default.** It took the
  host's address and moved the host to a port of its own choosing. The
  `api` resource is set not to be fronted, so the host listens on
  `https://localhost:44355` itself, as it does without Aspire.
- **Aspire 17's dashboard sends Microsoft figures on how the dashboard is
  used, by default, wherever it runs.** That is against section 2. The
  AppHost switches it off before anything starts, unless the person
  starting it has set the choice themselves. In runs here before the
  switch a connection to a usage-collection address was attempted; in the
  run after, none was.
- **Aspire adds helpers of its own:** one build step, a rebuilder per
  project, and an installer for the React packages. The API waits for its
  build and for nothing else.
- With telemetry on, the host's other log providers are removed so the
  console is not written twice; Serilog goes on writing the console and
  the file.

Not changed by this stage and not Aspire's: the ABP framework's own host
tries to reach an ABP address when it starts. That was so before.
Aspire's tooling also looks up package versions on the package source.

What was run here (there is no SQL Server on the build side):

- The AppHost started; the dashboard answered; the API started on 44355
  with the telemetry address Aspire gave it and answered its health
  address with an error, as expected with no database; the React watcher
  ran; the migrator was never started; Ctrl+C stopped everything.
- The API host by itself with a telemetry address: traces, logs and
  metrics were posted to a listener; each console line appeared once.
  Without an address: started and logged as before.

What was not run:

- The dashboard's pages were not seen: the headless browser here showed
  them blank. What the guide says they show is from Aspire's behaviour,
  not from looking.
- The migrator's start button.
- The `react` resource with its packages missing.
- Anything against SQL Server. The owner's first run of the guide section
  is the first.


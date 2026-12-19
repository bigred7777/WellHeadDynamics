# WellStrap Design

**Company:** Wellhead Dynamics
**Product:** WellStrap
**Solution and root namespace:** `WellheadDynamics.WellStrap`
**Status:** Approved by the owner on 2026-12-07. Revised the same day: no migration from the research data; demo data replaces the import.
**Domains (to be confirmed at a registrar):** wellstrap.com (product), wellheaddynamics.com (company)

## 1. Intent

WellStrap is a multi-tenant web product for oil and gas operators. It covers
well management, production gauging, and a wellbore schematic drawn live from
data. It is a new product. Its design is informed by the research data: an
existing database from an earlier application in the same field, studied to
learn what the domain needs.

No customer of that earlier application is migrated. WellStrap's schema is
designed fresh, free of the research data's structure.

The research data is a private reference only. It shows what the domain needs,
and its stored procedures record how tank volumes and well allocations are
calculated. None of its rows are loaded into WellStrap, and none of its data is
committed to the repository, because that data belongs to a real operator.

## 2. Goals, non-goals, anti-goals

**Goals**

- Operators manage wells, zones, leases and their status.
- Pumpers enter daily tank gauges, meter readings and run tickets per battery,
  and see daily production with allocation back to each well.
- Each well page shows a wellbore schematic drawn from current data.
- Operators are tenants. A tenant is on one of two tiers:
  - **Shared:** its data lives in the central database beside other tenants.
  - **Dedicated:** its data lives in its own database.
- Connection strings for dedicated tenants are stored in the central database
  with the tenant record.
- A demo data generator fills a tenant with a fictional operator's leases,
  wells, batteries and production, for development, automated tests and
  demonstrations.

**Non-goals (not in any stage planned so far)**

- Drilling reports, pumping unit inspections. (Injection entry was built in
  stage 3B and well events in stage 9.)
- Billing, payments, self-service sign-up.
- Offline or weak-signal data entry.
- Keeping the earlier application working against WellStrap databases.
- Migrating the earlier application's customers or importing the research data.

**Anti-goals (the product has failed if any of these happen)**

- One tenant can read or change another tenant's data.
- A tank volume, battery total or well allocation is calculated by a rule that
  is not written down. The calculations follow the research data's stored procedures'
  rules unless a different rule is decided and documented.
- Real data from the research data appears in the repository.
- A database credential for a dedicated tenant is exposed to a browser, a log,
  or a user who is not a host administrator.

## 3. Constraints

- **ABP free tier only.** No ABP commercial licence. No Pro modules, no SaaS
  module, no LeptonX or LeptonX Lite theme, no ABP React template, no ABP
  Admin Console.
- **Front end:** React, TypeScript, Vite, Tailwind CSS, shadcn/ui.
- **No Lepton theme visible anywhere.** Sign-in pages are our own, styled with
  Tailwind.
- **Database:** SQL Server. One schema for both tiers. Every tenant-owned
  table carries a tenant ID.
- **Deployment:** one site. The ASP.NET Core host serves the API, the sign-in
  pages and the built React app.
- **Tenant addressing:** each tenant has its own subdomain of the product
  domain, `{tenant}.wellstrap.com`.
- **Reference only:** `antosubash/abp-react` (MIT) may be read for how it wires
  sign-in and the tenant, user, role and permission screens. WellStrap must not
  depend on it. Any adapted code keeps its MIT notice.

## 4. Approaches considered

| Approach | Outcome |
|---|---|
| Single ASP.NET Core app with Blazor | Rejected. The owner wants React. |
| ASP.NET Core API with a separately deployed Angular or React app | Rejected. Two deployables for no benefit at this size. |
| Keep the research data's schema and add a tenant column to its ~150 tables and ~200 procedures and views | Rejected. Same rewrite cost as a new schema, more fragile, and the earlier application breaks anyway. |
| ABP Team licence with the official React UI, Admin Console and SaaS module | Rejected by the owner on cost. It would have supplied tiers, tenant database management and admin screens. |
| Free ABP with Angular | Rejected. The owner wants React. |
| **Free ABP with a custom React front end and a new schema** | **Chosen.** |

Consequence of the chosen approach: WellStrap builds for itself what the Team
licence would have supplied, namely tier handling, the connection string
screen, the tooling that creates and upgrades dedicated tenant databases, and
the tenant and user administration screens in React.

## 5. Architecture

- **Server:** ABP layered application (Domain, Application, EntityFrameworkCore,
  HttpApi, HttpApi.Host, DbMigrator) on EF Core and SQL Server.
- **Identity and sign-in:** ABP Identity and OpenIddict. The React app signs in
  with OpenID Connect authorization code flow with PKCE. Passwords are entered
  only on server-rendered pages.
- **Tenancy:** ABP multi-tenancy. Tenant resolved from the subdomain. Tenant
  records, tiers and connection strings live in the central (host) database.
  ABP's own module tables (identity, permissions, settings, audit) for a
  dedicated tenant live in that tenant's database.
- **Front end:** a Vite React app in `react/`, built into the host's static
  files. Server state through TanStack Query. Routing through TanStack Router.
- **Calculations:** tank volume, battery production and well allocation logic
  is written in C# in the domain layer. The research data's stored procedures are read
  as the specification of the rules. No historical numbers have to carry over,
  so exact agreement with the earlier application's output is not required; where it is wanted,
  it is a comparison the owner runs locally against the research data.
- **Row-level access:** from stage 5, a user sees only the wells and batteries
  assigned to them through routes, batteries, foremen and leases, as in the
  research data. Until then every user in a tenant sees all of its wells.
- **Demo data:** a generator creates a fictional operator in a tenant. It is
  deterministic, so every run produces the same data, and it deliberately
  includes awkward cases: a well that changes battery mid-month, a tank with a
  missed gauge, a commingled zone, a shut-in well. Its proportions (wells per
  battery, lift types, tank sizes, production rates) are modelled on the shape
  of the research data, never on its rows.

## 6. Stages

Each stage ends with working, testable software. Each gets its own plan.

| Stage | Contents |
|---|---|
| **1A Foundation** | Solution, tiers, tenant database tooling, subdomain resolution, sign-in pages, React shell, tenant administration, user and role administration, tenant isolation tests |
| **1B Wells** | Operator, lease, well, wellbore, completion, dated status and assignment history, lists, a minimal battery, the demo data generator for those records, well list and well overview screens. Detailed in `2026-12-07-wellstrap-stage-1b-wells-design.md` |
| **2A Well detail** | Strings (casing, liners, tubing, rods) and their components, hole sections, cement, perforations, plugs and junk, formation tops, fluid levels, demo data for them, and the well detail tabs. Detailed in `2026-12-07-wellstrap-stage-2a-well-detail-design.md` |
| **2B Schematic** | The wellbore schematic, drawn from the 2A records for today or any earlier date |
| **3A Battery gauging** | Tanks, strap tables, meters, daily gauges, meter readings, run tickets and direct entry, the stored daily volumes and their calculations, closing a period, the gauging list and the entry sheet. Detailed in `2026-12-08-wellstrap-stage-3a-gauging-design.md` |
| **3B Well tests and injection** | Well tests and injection readings |
| **4 Production views** | Battery daily production and per-well allocation views |
| **5 Access restrictions** | Limiting a user to some of a tenant's wells and batteries through routes, batteries, foremen and leases |
| **6 Surveys and trajectory** | Directional surveys, the calculated well path, and a schematic that follows it |
| **7 Field entry and starter roles** | A permission for what a pumper enters on a well, and four roles every tenant starts with |
| **8 Reports** | The Reports page: thirty reports on wells, downhole records, well production, battery production and injection, on screen, printed, or as a workbook. Detailed in `2026-12-09-wellstrap-stage-8-reports-design.md` |
| **9 Well events and downtime** | What happened to a well: when it went down and came back on, why, what failed and the work day by day; a pumper's mark down and back on; and allocation that gives a well down for part of a day a smaller share. Detailed in `2026-12-09-wellstrap-stage-9-well-events-design.md` |
| **10 Job costs and AFE** | What a job cost: cost lines against the days of an event's log, expense items and service companies, an AFE on the event with spent, remaining and over, three reports, and a permission without which no amount is sent. Detailed in `2026-12-10-wellstrap-stage-10-job-costs-design.md` |
| **11 Net production, partners and targets** | A well's production read gross or net from the interests on its completion, the partners in a well, daily targets for a completion and production set against them, and six reports. Detailed in `2026-12-10-wellstrap-stage-11-net-partners-targets-design.md` |
| **12 Daily drilling reports** | A drilling job as a well event with a report for each day: depth, mud check, a time log whose hours work themselves out, a bit record, costs by drilling class, a depth against days chart, a printable day page and three reports. Detailed in `2026-12-10-wellstrap-stage-12-drilling-reports-design.md` |
| **13 Monthly regulatory statement** | For a month, what each regulatory ID made and where it went: the tenant's own disposition codes given to meter types and run ticket dispositions, a statement by ID and battery that balances, a page that says what is not ready, three reports and a plain file. Worked out from stored production, never stored. Detailed in `2026-12-10-wellstrap-stage-13-regulatory-report-design.md` |
| **14 Pumping units** | The pumping unit and motor standing over a completion, dated, with the earlier ones kept; dated inspections with twelve graded parts; an expected speed and a due date worked out, never stored; a Pumping unit tab on the well and three reports. Detailed in `2026-12-11-wellstrap-stage-14-pumping-units-design.md` |
| **15 Test harness** | No product change. The test that failed about once a full run (a save lost on the shared SQLite test files) is fixed, and the demo load is run once and shared. Recorded in `2026-12-11-wellstrap-stage-15-seeding-failure.md` |
| **16 Graphs** | A well's production history by day or month on a linear or log scale with its target, its tests and its fluid level over time, and a battery's month, all from one set of SVG chart parts that print and carry their figures as a table. Detailed in `2026-12-11-wellstrap-stage-16-graphs-design.md` |
| **17 Time zones** | One time zone per tenant, chosen when the tenant is created and changed in Setup. Today, now and hours down are the tenant's, through clock changes; the browser works from the tenant's zone, not the device's; system stamps are kept in UTC and shown in the tenant's zone. Nothing stored is rewritten. | Detailed in `2026-12-12-wellstrap-stage-17-time-zones-design.md` |
| **18 Faster access checks** | No change in what anyone sees. A limited user's scope is asked of the database with their assignments in the question, so it reads what bears on them and not the whole tenant, and is worked out once per request. | Detailed in `2026-12-12-wellstrap-stage-18-access-scope-design.md` |
| **19 Status-only permission** | A permission to record a new status for a completion and nothing else, a tick on each status saying whether that permission may set it, and a Foreman starter role that holds it. | Detailed in `2026-12-12-wellstrap-stage-19-status-permission-design.md` |
| **20 Dated interests** | A completion's working, net oil and net gas interests become a dated history. Each day's net volume and net target uses the interests in force that day; the interest listing runs as of a date. | Detailed in `2026-12-12-wellstrap-stage-20-dated-interests-design.md` |
| **21 Two small speed fixes** | No change in what anyone sees. A request reads the tenant's profile row once, and a limited user's scope asks the completion history one column at a time, so its indexes are used. | Detailed in `2026-12-12-wellstrap-stage-21-small-speed-fixes-design.md` |
| **22 A SQL Server check the owner can run** | No change in what anyone sees. One test project that, told where a SQL Server is, makes its own database, proves the upgrade to dated interests on data, measures a limited user on 30,000 wells, writes a short result and drops the database. | Detailed in `2026-12-13-wellstrap-stage-22-sql-server-check-design.md` |
| **23 Reports on a large tenant** | No change in what anyone sees. A report finds a well's completions by lookup, and a user limited to a large share of a large tenant has the tenant's wells read once and theirs kept. | Detailed in `2026-12-13-wellstrap-stage-23-report-speed-design.md` |
| **24 Starting with Aspire** | No change in what anyone sees. A second way to start the product for development: one command starts the API host and the React watcher under Aspire's dashboard, with the migrator one click away. The first way is unchanged. | Detailed in `2026-12-13-wellstrap-stage-24-aspire-design.md` |
| **25 Reports read without tracking** | No change in what anyone sees. A report's reading is not kept under watch for changes, so the end of the request no longer looks through every record it read. | Detailed in `2026-12-13-wellstrap-stage-25-report-untracked-design.md` |
| **26 More ways to limit a user** | A user can also be limited by area office, engineer, well group, status and wells named one by one, added to the six ways there already. | Detailed in `2026-12-14-wellstrap-stage-26-more-access-kinds-design.md`; mockups in `docs/mockups/stage-26/` |
| **27 Settings for running in production** | No change in what anyone sees. Outside development the site and the upgrade command take their secrets from outside and refuse to start on a missing one or one from the repository; the sign-in certificate is supplied by thumbprint or file. Follows `docs/operations/readiness-review.md`. | Detailed in `2026-12-14-wellstrap-stage-27-production-settings-design.md` |
| **28 Putting it on shared Windows hosting** | No change in what anyone sees. A guide from a fresh hosting account to a signed-in administrator, a script that runs the upgrade command against the hosted database, and a daily log that no longer keeps the site's own health question. | |
| **29 Email for forgotten passwords** | A user who forgets a password asks for a link by mail and chooses a new one at their own address. Mail goes through a provider chosen by a setting: the owner's mail service, or any mail server. With neither, the link is not offered. The host side has an Email page that shows what is set up and sends a test. | |

## 7. Stage 1A requirements

**Tiers**

- A tenant has a tier, `Shared` or `Dedicated`.
- A `Dedicated` tenant must have a connection string. A `Shared` tenant must
  not.
- A tenant's tier cannot be changed once it holds data. Moving data between
  tiers is out of scope.

**Tenant administration (host administrators only)**

- List tenants with name, tier and active state.
- Create a tenant with a name, tier, administrator email and password, and for
  `Dedicated` a connection string.
- Test a connection string before saving it.
- Activate and deactivate a tenant. A deactivated tenant's users cannot sign in
  or call the API.
- A connection string is encrypted at rest. It is never returned to the
  browser with its password; the password is masked.

**Tenant database tooling**

- Creating a `Dedicated` tenant creates its database, applies the schema and
  seeds its administrator user and default roles.
- Creating a `Dedicated` tenant with a connection string that cannot be reached
  fails with a clear message and leaves no tenant record behind.
- One upgrade command applies pending schema changes to the central database
  and to every dedicated tenant database, and reports each database's result.

**Addressing and sign-in**

- `{tenant}.wellstrap.com` resolves the tenant by its name. An unknown
  subdomain shows a "tenant not found" response and never falls back to the
  host or to another tenant.
- The bare product domain is the host side, for host administrators.
- Sign-in, forgot-password and reset-password pages are WellStrap's own,
  styled with Tailwind. Self-registration is off.

**React shell**

- Signed-out users are sent to sign-in. Signed-in users see a layout with
  navigation that shows only what their permissions allow.
- The app reads the current user, tenant and granted permissions from ABP's
  application configuration endpoint.

**User and role administration (per tenant)**

- List, create, edit, deactivate users. Assign roles.
- List, create, edit roles. Grant and revoke permissions for a role.
- Assignment of users to routes, batteries, foremen and leases belongs to
  stage 5.

**Tests**

- A user in one tenant cannot read or change another tenant's users, in the
  shared tier and in the dedicated tier.
- A dedicated tenant's users are stored in its own database and not in the
  central database.

## 8. Decisions made by the builder, for the owner to correct

- shadcn/ui is used on top of Tailwind.
- TanStack Router and TanStack Query are used in the React app.
- ABP's plain "Basic" theme package stays installed underneath because ABP's
  server-side account module needs a theme, but none of its pages are shown.
- The React app is developed in `react/` and published into the host's
  `wwwroot`.
- The repository root is `C:\Projects\WellheadDynamics\WellStrap`.

## 9. How the work is carried out

The assistant's shell cannot reach the owner's SQL Server. The assistant writes
the code and runs automated tests that use an in-process SQLite database.
Steps that need the real SQL Server (creating databases, running the upgrade
command) are run by the owner with commands the plan
provides.

## 10. Open items

- Confirm both domains at a registrar and run a trademark check on both names.
- The read-only study of the research data's structure for stage 1B is done,
  through a restricted read-only connection. Later stages repeat it for their
  own areas.
- The research data's triggers around gauging were read for stage 3A: they
  refresh summary tables, which WellStrap replaces with a domain service that
  recalculates stored daily volumes in the save that changes an entry. Those
  around well tests and injection were read for stage 3B and work the same
  way; injection volumes are stored and rebuilt per meter, and a well test
  stores its own rates.
- Stage 3B is built. Well tests carry a "use for allocation" mark that
  stage 4 reads; run time (down time) was left out of 3B and was built
  in stage 9.
- Stage 4 is built: each gauged day's battery production is shared among
  the battery's wells by their tests in use, stored per well per day, and
  redone by the save that changes a figure, a test, an assignment or a
  status flag. Closed days are redone only when their battery figure
  changes or when someone who may close periods asks for it.
- Run time (down time) was not built in stage 4: a well that was down was
  shown only by its status. Stage 9 built it since: a well is marked down
  and back on, and allocation gives a well down for part of a day a
  smaller share. This is no longer open.
- The default Shut-in and Temporarily abandoned statuses take part in
  allocation for new tenants. A tenant created earlier keeps its flags and
  ticks them in Setup (guide step 14).
- Monthly figures on the production screens are sums of the stored days;
  there are no stored month totals, and no regulatory report yet.
- Stage 5 is built. A user is unlimited until an administrator limits them
  to operators, leases, routes, batteries, foremen or superintendents; every
  application service asks one scope service, and a test fails for any
  service method that has not been decided as scoped or open.
- Stage 18 is built: a limited user's scope is asked of the database with
  their assignments in the question and worked out once per request.
  Stage 21 made the scope ask the history one column at a time, so the
  indexes it already had are used, and made a request read the tenant's
  profile row once.
  Still open: queries are handed the list of well ids a user sees, which
  is slow for a user limited to nearly all of a very large tenant (measured
  in the stage 18 design, on the test database only); and how SQL Server
  runs these questions has not been seen on a real database.
- Stage 22 is built and the owner has run it on SQL Server 2019 with
  30,000 wells: the upgrade to dated interests moved its data correctly,
  and the well list's first page took 0.76 s for a user limited to nearly
  every well, so reworking how queries are limited is not needed for the
  well list. The well list report took 133 s, which became stage 23.
- Stage 23 is built: on the owner's SQL Server the well list report for
  a user limited to nearly every well of 30,000 went from 133 s to 15 s.
  Stage 25 found the rest: on the owner's SQL Server 15 s became 3.0 s. Still open: a user with more than 2,000 wells that are less
  than a quarter of a very large tenant is still read by the id list; and
  two scans of the history's primary index during the scope are
  unexplained.
- Area office, engineer, well group, status and single-well assignments were
  left out of stage 5 and built in stage 26. Still left out: a way to
  narrow one kind by another, limits that follow history, and different
  limits for seeing and for changing.
- Stage 6 is built. A wellbore has directional surveys, one of them
  definitive; positions are worked out by minimum curvature on every read
  and nothing calculated is stored. True vertical depth appears beside
  measured depth on perforations, plugs, formation tops and total depth, and
  the schematic can be laid along the path.
- Surveys carry no error model, no anti-collision check and no magnetic or
  grid correction: azimuths are used as entered, and the reference they were
  measured from is recorded but not applied. Lease-line and target checks
  are not built.
- Stage 6 was the last stage in section 6's list.
- Stage 7 is built: a permission for field entry on wells (fluid levels,
  and a wellbore's location and directions) and four starter roles per
  tenant. It came from a study of the research data's roles.
- Stage 19 is built: "Change well status" lets its holder record a new
  status and nothing else, limited to the statuses a tenant leaves ticked.
  The limit is one list for the tenant, not one per user as the research
  data had.
- Run times, downtime (marking wells down and on) and pumping unit
  inspections are entered by pumpers in the research data and are not built.
- Stage 8 is built: thirty reports, each on screen, printed or downloaded
  as a workbook, each showing a user only the wells and batteries they may
  see. Left for later stages: net and target reports (interests and
  targets are not modelled), the regulatory monthly report, well
  performance over time, an alternate production month, and exports a
  user defines. (Graphs came in stage 16.)
- Stage 9 is built: well events with a daily log, marking a well down and
  back on with the field entry permission, and allocation by the part of
  the day a well was up. (A status-only permission came in stage 19.)
- Stage 10 is built: job costs against the days of an event's log, an AFE
  on the event, expense items and service companies, and three reports
  (thirty-five in all). Amounts are seen only with the Job costs
  permission.
- Stage 11 is built: net volumes, partners and targets, and the net and
  target reports stage 8 left out (forty-one reports in all). A completion's
  interests were one undated set until stage 20 dated them. Left for
  later: a second set of targets, net figures on the battery pages, the
  regulatory monthly report, and prices or revenue.
- Stage 12 is built: daily drilling reports (forty-four reports in all).
  Left out of it: bottom-hole assemblies, drill string, bit jets and dull
  grading, pump hydraulics, mud products as their own table, recurring
  costs and non-productive time, and tying survey stations to a report
  day.
- Run time was studied for stage 12 and found to be in effect empty in
  the research data, so it was not built. Still unbuilt from the research
  data's areas: pipe tally, pumping-unit records and inspections, and
  user-defined job sheets.
- Stage 13 is built: the monthly regulatory statement (forty-seven
  reports in all). Left out of it: any agency's own form or upload
  format, filing or sending anything, a stored or locked copy of a
  filed month, amended statements, purchaser and transporter on the
  statement, water and injection statements, and a flag saying whether a
  line is an oil lease or a gas well.
- Stage 14 is built: pumping units and their inspections (fifty reports
  in all). Left out of it: manufacturers' catalogues, billing for an
  inspection, torque and rod-load arithmetic, amp and volt readings, and
  a unit tracked as an asset that moves between wells.
- After stage 14 nothing of weight is left in the research data. Still
  unbuilt from it, all small there: pipe tally (joint by joint lengths on
  a string), compressors and surface pumps with their readings,
  user-defined job sheets, and run time (cycle timers and pump-off
  controllers).
- Stage 16 is built: four graphs. Left out of it: graphs of injection and
  on the report pages, zooming and hovering for a value, a fitted decline,
  and perforation tops and pump depth on the fluid level graph.
- Left for later: a currency, invoices and vendor tickets, approval and
  supplements of an AFE, an AFE broken down by expense item, costs that
  are not part of a well event (lease-level expenses), and export to an
  accounting system.
- Not built: run time (cycle timers), a lease's
  "maximum days down" limit, and downtime for batteries, compressors or
  surface pumps.
- Stage 17 is built: each tenant has one time zone, and today, now and
  hours down are worked out in it. Event times are still stored as typed,
  with no zone of their own, and are read in the tenant's. Left out: a
  zone per user, lease or well, and showing a time in the reader's own
  zone.

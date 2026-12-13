# WellStrap stage 22: a SQL Server check the owner can run

Date: 2026-12-13. Status: design, for approval.

## 1. Intent

Every automated test runs on SQLite. Two things that matter have never
run on SQL Server, which is what the product ships on:

- the migrations, from the first to the last, including stage 20's, which
  moves data and uses SQL Server's own function for a new id;
- the slow case measured in stage 18 (a user limited to nearly all of a
  very large tenant), and whether SQL Server answers the access scope's
  questions from the indexes.

The builder cannot reach a SQL Server and must not handle the owner's
credentials. This stage gives the owner one command to run on their own
machine that checks the first and measures the second, and writes what it
found to a file.

## 2. Goals, non-goals, anti-goals

Goals
- One command, run by the owner, against a scratch database it makes and
  removes itself.
- A plain result file: what passed, what failed, and the measurements.
- A clear rule for what the measurements decide (section 7).

Non-goals
- Running the whole test suite on SQL Server.
- Any change to the product. This stage adds a test project and a page of
  the guide.
- Fixing the slow case. That is the next stage only if the numbers say so.

Anti-goals
- Touching a database that already exists. The check must refuse.
- A connection string, a server name or a password in the repository, in
  the result file's first lines, or in anything sent to the builder.
- A check that runs by accident in an ordinary test run.

## 3. Approaches

- **A test project that skips itself unless told where SQL Server is
  (chosen).** It reuses the test harness the other projects use, runs with
  `dotnet test`, and is inert without its environment variable.
- A command-line tool. More to build and to keep working, for the same
  result.
- Scripts in T-SQL. The builder cannot run them, so they would be
  delivered untested; and they could not call the product's own code,
  which is what needs measuring.

Where it can, the check uses the product's code and the database library
and not hand-written SQL, so that the same code can be run here against
SQLite before the owner ever runs it against SQL Server.

## 4. How it is run

The owner sets one environment variable to a connection string for a
database that does not exist yet, on a server where their login may create
and drop databases, and runs the one project:

    WELLSTRAP_SQLSERVER_CHECK = Server=localhost;Database=WellStrapCheck;Trusted_Connection=True;TrustServerCertificate=True
    dotnet test test/WellheadDynamics.WellStrap.SqlServer.Check

Without the variable every check reports "skipped". With it:

1. **Refuse or create.** If the named database exists, stop with a message
   saying so and touch nothing. Otherwise go on; the first migration
   creates it.
2. **Migrate up to just before stage 20.** Apply every migration before
   `DatedInterests`.
3. **Old-shape data.** Put in a few wells and completions and set the three
   old interest columns on them: one with all three, one with one, one with
   none.
4. **Migrate to the end.** This runs stage 20's data move for real, and
   every later migration.
5. **Check the move.** Each completion that had interests has exactly one
   entry, with those values, dated its first record, with an id; the one
   that had none has no entry. The model has no pending changes.
6. **The large tenant.** 30,000 wells with three history rows each, made
   through the database library in batches.
7. **Measure.** For a user limited to one route of 40 wells, and for a user
   limited to nearly everything: the time and the rows read for the scope,
   the first page of the well list, and the well list report.
8. **Indexes.** Ask SQL Server how many times each index on the completion
   history was searched and how many times scanned while the scope ran.
9. **Write the result** to `sql-server-check-result.txt` beside the test
   output, and print where it is.
10. **Drop the database** it created, whether the checks passed or not.
    If dropping fails, say so and name the database.

The result file names the SQL Server version and the database name, and
not the server, the login or the connection string.

## 5. What can be proved here, and what cannot

- Steps 6 and 7 use only the product's code and the database library. They
  are run here against SQLite, behind a second switch used only by the
  builder, so that they are known to work before the owner runs them.
- Steps 2 to 5, 8 and 10 can only run on SQL Server. They are written to
  be as small as they can be, and the owner's first run is their first
  run. If one fails, the result file says which step and why, and the
  database is still dropped.

## 6. The result file

Plain text, short enough to paste into a message:

- SQL Server version; database name; date.
- Each step: passed, failed with the reason, or skipped.
- A table of the measurements: what was asked, seconds, rows read.
- A table of the history's indexes: searches, scans.

## 7. What the numbers decide

- **The upgrade.** If steps 2 to 5 pass, stage 20's migration is safe to
  run on a database with data (after a backup, as always).
- **The filter rework.** If the first page of the well list for the user
  limited to nearly everything takes more than two seconds, the rework is
  the next stage. If it takes less, the open item is closed as not needed
  on SQL Server.
- **The indexes.** If the history's four column indexes show searches and
  no scans from the scope, stage 21 did what it set out to. If they show
  scans, that is a finding to look at with the plan in hand.

## 8. Testing

- With no environment variable, every check is reported as skipped and
  nothing is connected to (run here).
- The large tenant and the measurements run here on SQLite and produce a
  result file of the designed shape.
- The refusal: against a database that exists, nothing is changed. Here
  this is tested on the piece that decides, with a stand-in for "exists".
- The result file never contains the connection string (tested with a
  made-up one).

## 9. Left to the builder

- The batch size for making the large tenant.
- Whether the measurements are taken once or as the better of two runs.
- The exact wording of the result file.

## 10. Guide

A short section in `docs/operations/first-run.md`: what the check is for,
the two lines to run it, what login it needs, where the result is, and
that the database it makes is removed.

## 11. As built

What has been run, and where:

- **Run here, on the test database:** the settings and the refusal to read
  a connection string that names no database; the result file's shape and
  that it never holds the connection string; the step runner (a failed
  step makes the later ones "not run"); the large tenant (step 6) and the
  measurements (step 7) at 2,000 and at 30,000 wells; the rule that a
  database that was already there is neither migrated nor dropped, on a
  file standing in for it; the arithmetic of the index counts.
- **Run here against a server address that does not answer:** the check
  fails at step 1, marks every later step "not run", attempts no drop and
  writes a result with nothing of the connection string in it.
- **Never run anywhere yet:** steps 1 to 5, 8 and 10 against a real SQL
  Server — creating the database, migrating part-way, the old-shape data,
  the migration to the end, the check of the move, the index counts and
  the drop. The product's migrations are written for SQL Server and cannot
  be applied to the test database, so these could not be rehearsed. The
  owner's first run is their first run.

On the test database, 30,000 wells: a route of 40 wells — scope 0.05 s
(53 rows read), well list first page 0.4 s, well list report 0.5 s; nearly
every well — scope 0.3 s, first page 7.9 s, report 225 s. These say
nothing about SQL Server; they are the figures the owner's run is to be
compared with.

Choices made while building:

- The check works as a tenant known only by an id. No tenant record and no
  tenant database are made.
- The steps before the application starts (1 and 2) and the drop (10) sit
  in a fixture around the test, because the database has to be there
  before the application opens it and let go of before it is dropped.
- The index counts (step 8) are taken around one more asking of each
  user's scope, after the measurements, so that they count the scope
  alone. If the login may not read them, that step is reported as failed
  and the rest still stands.
- Batches of 1,000 wells; each measurement is taken once.
- The drop asks first whether the database is there, so a run that failed
  before creating it does not report a failed drop.


### The owner's first run (SQL Server 2019)

Steps 1 to 4 passed: the database was created, migrated part-way, loaded,
and migrated to the end, and it was dropped afterwards. Step 5 failed, and
the fault was in the check, not in the migration: the check sent its
old-shape interests as decimal(18,2), the database library's default for a
decimal, so 0.825 was stored as 0.83 before the migration ever ran. Both
the old columns and the new ones are decimal(9,8), and the move copies one
to the other. The check now sends those values as decimal(9,8) and reads
the old columns back before migrating, so a fault in its own data shows in
the "Old-shape data" step and not as a fault in the move. Steps 6 to 8
have still not run on SQL Server.

### The owner's second run (SQL Server 2019, 30,000 wells)

Every step passed, including the check of the move and the drop.

| Asked | A route of 40 wells | Nearly every well |
|---|---|---|
| The scope | 0.79 s (first query of the run) | 0.17 s |
| The scope, asked again | 0.001 s | 0.001 s |
| The well list, first page | 0.64 s | 0.76 s |
| The well list report | 1.16 s | 133.4 s |

While each scope was asked for once: the route index was searched twice,
the completion-and-date index four times, the history's primary index was
scanned twice, and no other index was touched.

What this decided: the upgrade to dated interests is proved on SQL Server;
the well list is under two seconds, so reworking how queries are limited
is not needed for it; the report's 133 seconds became stage 23. The two
scans of the primary index have not been explained; the scope is fast at
this size, and the question stays open.


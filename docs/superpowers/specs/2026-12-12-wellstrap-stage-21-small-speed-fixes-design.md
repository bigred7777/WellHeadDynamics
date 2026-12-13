# WellStrap stage 21: two small speed fixes

Date: 2026-12-12. Status: built; see section 8.

## 1. Intent

Stage 18 counted what a request reads and found two costs it did not set
out to fix. Both are small, certain, and touch no screen.

- Each time the product works out which database a tenant's data is in, it
  reads the tenant's profile row from the host database to check the
  tenant is still active. That is once for every kind of record a request
  touches.
- A limited user's scope asks the history table for rows naming one of
  their routes, batteries, foremen or superintendents. No index covers any
  of those four columns, so the database reads the whole table to answer.

## 2. Goals, non-goals, anti-goals

Goals
- A request reads a tenant's profile row at most once.
- The history table has an index for each of the four columns the scope
  asks by, and the scope's questions are shaped so each can use its own.
- No answer changes.

Non-goals
- Nothing is remembered from one request to the next.
- The lists of well ids handed to later queries (stage 18's measured slow
  case) are not touched.
- No screen, no mockup, no new guide step.

Anti-goals
- A tenant that has been switched off going on working, even briefly.
- A second kind of memo with its own rules. The profile check is kept the
  way the access scope is kept: in the unit of work.

## 3. Approaches

**The profile read**
- **Keep the answer for the unit of work (chosen).** A unit of work is one
  request. The first check reads the row; later checks reuse it. Outside a
  unit of work nothing is kept. A switched-off tenant is refused from its
  next request, as now.
- Keep it in the process for some seconds. Saves more, but a tenant just
  switched off could go on working for that long, and for longer on other
  servers. Rejected.
- Keep it in a per-request service. The tenant store is also resolved
  outside requests, where such a service would live as long as the
  process. Rejected as unsafe.

**The history scan**
- **Four indexes, and one question per kind (chosen).** Each question
  filters by one column and can use that column's index. Their results are
  joined in memory; the sets are the user's own, so small.
- Four indexes and the present single question. Whether a database uses
  several indexes to answer an "or" is its own choice; the test database
  does not.
- One wide index over all four columns. Useful only for the first column.

## 4. The profile check

`WellStrapTenantStore.ApplyAsync` asks whether the tenant's profile is
active. That answer is kept in the current unit of work's items, by tenant
id. `TenantProfileRepository`'s insert, update and delete drop what is
kept for that tenant in the current unit of work, so a request that
switches a tenant sees its own change. With no unit of work the row is
read every time, as today.

## 5. The indexes and the questions

One migration adds four indexes to the completion history, on route,
battery, foreman and superintendent. Each also carries the completion and
the date, so the "in force today" test can be answered from the index.

`AccessScope.ReachAsync` asks for wells through an assignment once for
each kind the user has anything assigned for, and unites the answers. The
"batteries fed today by seen wells" question is unchanged.

## 6. Testing

- A unit of work that touches several kinds of record reads the profile
  row once (it reads it several times before this stage; the test is
  written first and fails).
- A tenant switched off is refused in the next unit of work; a switch made
  inside a unit of work is seen in that unit of work.
- Outside a unit of work every check reads the row.
- The scope still equals the reference method (stage 18's tests, as they
  stand) and still reads in proportion to what the user is assigned; the
  bound in the 30,000-well test is not raised.
- On the test database, the query plan of each per-kind question names its
  index. SQL Server's own choice of plan cannot be checked here and is
  said so in "As built".
- The model has no pending changes after the migration.

## 7. Left to the builder

- The exact column order of each index, guided by the test database's
  plan.
- Whether the kept profile answer is the flag alone or the profile.

## 8. As built

Built as designed, with these differences and additions.

- **The profile check.** A unit of work that touched five kinds of record
  read the tenant's profile row five times; it now reads it once, on both
  tiers. What is kept is the flag alone, by tenant, in the unit of work's
  items (`TenantActiveMemo`). The profile repository's insert, update and
  delete drop it for that tenant before they write. With no unit of work
  every check reads the row, as before.
- **One command, not four.** The questions by route, battery, foreman and
  superintendent are sent as one command that unites up to four parts, one
  for each kind the user has anything assigned for. Each part picks by one
  column. That is one trip to the database where the design said four, and
  the question for "batteries fed by seen wells" uses the same union as its
  inner question.
- **No index was added, because the indexes were already there.** This
  design, and stage 18's write-up before it, said the history had no index
  on route, battery, foreman or superintendent. That was wrong: each has
  had one since the table was made. What kept them from being used was the
  question, which picked rows by one column "or" another. Asked about one
  column at a time, the database uses each index. So there is no migration
  in this stage and section 5's indexes were not built.
- **An index that did harm, tried and taken out.** Wider indexes leading
  with the tenant were built first. The full test run then failed the
  well list's two-second test at over sixteen seconds: the test database,
  which keeps no statistics, began using one of the new indexes to walk a
  whole tenant's history when working out each well's current status. They
  were removed. The lesson is kept here because the same mistake is easy
  to make again.
- **What the test database does now.** Its own account of each query shows
  every part searching its column's index and settling "in force today"
  from the completion-and-date index; no table is read whole. A test holds
  this.
- **What was not checked.** SQL Server chooses its own plans and none could
  be looked at here. The shape of the questions gives it what it needs;
  whether it uses the indexes is to be seen on a real database with real
  volumes.
- **No answer changed.** Stage 18's comparison with the earlier method and
  its bounds on the 30,000-well tenant pass as they stood.

Still open from stage 18: the list of well ids handed to later queries for
a user who sees most of a very large tenant.

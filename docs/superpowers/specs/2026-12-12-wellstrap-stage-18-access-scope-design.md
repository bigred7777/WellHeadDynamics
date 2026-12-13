# WellStrap stage 18: faster access checks for limited users

Date: 2026-12-12. Status: built; see section 11.

## 1. Intent

A limited user sees only certain wells and batteries (stage 5). What they
see is worked out afresh on every request, by loading every completion and
every assignment-history row in the tenant and sorting them out in memory.
That is unnoticeable with 300 wells and a real cost with 30,000. This stage
makes the work proportional to what the user is assigned, not to the size
of the tenant, without changing a single answer.

## 2. Goals, non-goals, anti-goals

Goals
- The scope of a limited user reads only rows that bear on what they are
  assigned.
- A request works its scope out once, however many times it asks.
- Every answer is the same as before: the same wells, batteries and leases
  for every user, on both tiers.

Non-goals
- No change for unlimited users, who are not looked up at all today.
- No change to how the lists of visible wells are used inside other
  queries. It is measured here and written up, not rebuilt.
- No new kinds of assignment, and no screen changes. There are no mockups
  for this stage because nothing a user looks at changes.

Anti-goals
- A user seeing a well they have just lost, or not seeing one they were
  just given. Nothing is remembered from one request to the next.
- A second, stored copy of "where each completion stands today" that could
  drift from the history it is taken from.

## 3. Constraints

- `AccessScope` keeps its public methods and their meaning; about a hundred
  call sites use them and none changes.
- SQL Server in production and SQLite files in tests: the query must
  translate on both.
- No schema change and no migration. The index on a completion's history
  by completion and date (newest first) already exists.
- "Today" is the tenant's (stage 17).

## 4. Approaches

- **Ask the database only for what matches (chosen).** The row in force
  today for a completion is the history row dated today or earlier with no
  later such row. That condition is put in the query, together with "names
  one of the user's routes, batteries, foremen or superintendents", so the
  database returns only the rows that count. Nothing stored, nothing to go
  stale.
- **Store each completion's current assignment.** Faster still, but a
  second copy to keep right, and future-dated rows would need a job at each
  tenant's midnight. Rejected: drift is the fault this product was built to
  avoid.
- **Remember each user's scope for a few minutes.** Fastest and simplest,
  but access changes would arrive late. Rejected.

## 5. The query

`ReachAsync` is rewritten; its result is unchanged.

- **In force today.** A queryable of history rows with
  `EffectiveDate <= today` for which no other row of the same completion
  has a later date that is also `<= today`.
- **Wells through the lease.** As now: wells whose lease is assigned or
  belongs to an assigned operator. The lease ids are a small list; the
  wells are selected by it.
- **Wells through an assignment.** Rows in force today that name an
  assigned route, battery, foreman or superintendent, joined to their
  completion for the well id. Skipped when the user has none of those four
  kinds assigned.
- **Batteries.** Those assigned; those on an assigned route or of an
  assigned operator; and the battery named by the row in force today of any
  completion of a well the user sees. The last is one query: rows in force
  today with a battery, whose completion's well is among the seen wells.
  Where the seen wells came only from leases, the query is written against
  the leases, not a list of well ids.
- A limited user with nothing assigned still reads nothing.

## 6. Once per request

The result is kept for the length of the current unit of work, which in
this product is one request. It is kept under the user, the tenant and the
tenant's today.

It is dropped when that same unit of work saves a change to anything the
scope is worked out from: a user's access switch or assignments, a well, a
lease, a battery, a completion or a completion's history. The database
context does the dropping when it saves, so no service has to remember to.
With no unit of work, nothing is kept.

`WouldSeeAsync`, which judges a well before it is saved, is unchanged.

## 7. Lists of visible wells in other queries

Left as they are. This stage measures, on the large generated tenant, a
well list and a report for a user who sees most of the tenant, and records
what it finds in "As built" and in the parent design's open items.

## 8. Testing

- **Same answers.** The present method is copied into the test project as
  the reference. For the demo tenant and for many generated selections
  (each kind alone, mixtures, none, future-dated and superseded rows, wells
  with several completions, wells with none), wells, batteries and leases
  from the new method equal the reference's. On both tiers.
- **Proportional.** On a generated tenant of 30,000 wells with three
  history rows each, a user assigned one route of 40 wells: the test counts
  the rows the scope's queries return and fails above a small multiple of
  what the user sees. It counts rows, not seconds.
- **Once.** A service call that asks for the scope several times runs the
  scope's queries once. A change to an assignment in the same unit of work
  is seen by the next ask.
- The existing access tests, the every-service-method guard and the whole
  suite pass unchanged.

## 9. Left to the builder

- How rows are counted in the proportional test (a command interceptor or
  a counting wrapper).
- Whether the "in force today" queryable lives in `AccessScope` or beside
  the completion history, if other code would use it.
- The size of the generated tenant, if 30,000 makes the test too slow; it
  must stay large enough that the old method would fail it.

## 10. Guide

No new step. Step 15 (limiting a user) already exercises this and must
read exactly as before.

## 11. As built

Built as designed, with these differences and additions.

- **The query.** The rows in force today are picked out by the database
  (a row dated today or earlier with no later such row for the same
  completion) and filtered by what the user is assigned in the same
  question. Wells through a lease, wells through an assignment, a user's
  own batteries and the batteries fed by seen wells are four small
  questions. A limited user with nothing assigned asks none.
- **What it reads.** On a generated tenant of 30,000 wells and 90,000
  history rows, a user with one route of 40 wells went from 240,022 reads
  to under 400, and a user with one lease of 25 wells to under 250. A test
  holds both.
- **Once per request.** The current user's selection and reach are kept in
  the unit of work. The database context empties what is kept just before
  it saves a change to a user's access or assignments, a well, a lease, a
  battery, a completion or a completion's history. Each ask is handed its
  own copy of the sets. A selection handed in (an administrator previewing
  someone's access) is never kept.
- **A separate unit of work.** A save made in its own, separate unit of
  work does not empty the outer one's memo.
- **Leases.** The leases a user may pick from are still found from the
  wells they see; that was already proportional.
- **No index was added.** (Corrected in stage 21: this entry first said the
  history had no index on route, battery, foreman or superintendent. It
  has one on each. The database read the whole table because the question
  picked rows by one column "or" another; stage 21 asks one column at a
  time.)
- **Proof of sameness.** The earlier method is kept in the test project as
  `ReferenceReach`. The scope equals it for eighteen selections on a
  hand-built tenant on both tiers, at three different "todays", and for
  each kind alone and twenty-four mixtures on the demo tenant.
- **Counting.** `RowsRead.Count` counts the reads a piece of a test makes
  (rows, plus one per command for finding the end).

### Measured: a user who sees most of a large tenant

The non-goal in section 2 was measured, on the test database (SQLite), for
a user limited to a lease holding 29,976 of 30,001 wells.

| | Reads | Time |
|---|---|---|
| The scope itself | 29,994 | 0.6 s |
| The scope, asked again in the request | 0 | under 0.01 s |
| The well list, first page | 56 | 9.2 s |
| The well list report | 60,104 | 145 s |

The scope is no longer the cost. The cost is the list of 29,976 well ids
handed into each query that follows: the test database checks every row
against that list one id at a time. SQL Server is expected to handle such
a list far better, but that has not been measured. A limited user normally
sees a small part of a tenant, where the list is short; a user limited to
nearly everything is the bad case. The remedy is to hand queries the
user's limits themselves (a filter the database applies) and not a list of
ids, which touches about a hundred call sites and is a stage of its own.

### Also found

Opening a table reads the tenant's own profile row from the host database
each time, several times in one request. It is one row by its key, but it
is not kept. It predates this stage and was left alone.

# WellStrap stage 23: reports on a large tenant

Parent design: `2026-12-07-wellstrap-design.md`. Follows stage 22, the SQL
Server check.

## 1. Why

The owner ran the stage 22 check on SQL Server 2019 with 30,000 wells. It
passed. For a user limited to nearly every well:

| Asked | Seconds |
|---|---|
| The scope | 0.17 |
| The well list, first page | 0.76 |
| The well list report | 133.4 |

The well list is under the two-second line set in stage 22, so the rework
of how queries are limited is not needed for it, and that open item is
closed for the well list. The report is not usable at that size.

## 2. What was measured

On the test database, the report's parts, at 5,000 and 10,000 wells:

| Part | Who | 5,000 | 10,000 |
|---|---|---|---|
| Reading wells and completions | unlimited | 0.7 s | 1.9 s |
| Reading wells and completions | limited to nearly all | 4.9 s | 19.0 s |
| Building the rows | unlimited | 0.7 s | 3.2 s |
| Building the rows | limited to nearly all | 1.0 s | 3.9 s |

Two parts quadruple when the wells double.

- **Building the rows.** `ReportWorld.CompletionsOf(wellId)` searches every
  completion the run holds to find one well's. A report that goes well by
  well does that once per well. It is slow for every user, limited or not,
  and every report that calls it pays.
- **Reading for a limited user.** The wells and completions are asked for
  with the list of visible well ids in the question. This is the cost
  stage 18 left open.

How the 133 seconds on SQL Server divide between the two is not known: the
check timed the report as a whole.

## 3. Goals, and what this is not

- The well list report for a user limited to nearly every well of a
  30,000-well tenant finishes in seconds, not minutes, here and on SQL
  Server.
- No report shows anything different from what it shows today, to any
  user. A limited user's report still holds only their wells.
- Not in this stage: changing how the screens' queries are limited (the
  well list measured well); paging or streaming reports; changing what any
  report contains.
- It would be a failure if a limited user's report could reach a well
  outside their scope, even by a filter id sent by hand.

## 4. Approaches

**Row building**

- *A lookup by well, made once per run (picked).* When the world is read,
  group the completions by well, in completion-number order.
  `CompletionsOf` answers from that. Same answers, one pass.
- *Leave `CompletionsOf` and fix each report.* More places to change and
  the next report written falls into the same hole.

**Reading for a limited user**

- *Read the tenant's rows once and keep the user's (picked, for large
  scopes).* When the user sees more than a set number of wells, ask for
  the tenant's wells and completions without the id list and drop, in
  memory, every row whose well is not in the user's set, before anything
  else sees them. The world then holds exactly what it holds today. For a
  small scope the id list stays, since it is fast and reads little.
- *Put the scope's own question inside the report's query.* The fullest
  answer, and the rework stage 18 parked. It touches how the scope is
  expressed everywhere; the well list's measurement says it is not needed
  yet.
- *Send the id list in pieces.* Still reads through the list once per
  piece; does not remove the cost, only spreads it.

The switch-over point is set by measuring where the two ways cross on the
test database, and written down with the measurement.

## 5. The design

- `ReportWorld.LoadAsync` builds a lookup from well to its completions and
  `CompletionsOf` reads from it. Its result and order do not change.
- `ReportWorld.LoadAsync` chooses how to read: with the id list when the
  visible wells number at or under the switch-over point, otherwise the
  whole tenant filtered in memory by the same set. Both paths end in the
  same filter, so what the world holds does not depend on the path.
- Other places in the reports that ask by a list of well ids (found while
  building) are left as they are unless the same measurement shows them
  slow; any left are listed in "As built".
- The SQL Server check times the report's two parts separately, for both
  users, so the owner's next run shows where the time now goes.

## 6. Testing

- For every report that the existing tests run, a limited user's rows are
  the same by both reading paths (the switch-over point is forced low and
  high in a test).
- A limited user above the switch-over point still gets no row, total or
  name for a well outside their scope, including when a filter id for
  such a well is sent.
- `CompletionsOf` gives the same completions in the same order as before
  for a well with one, several and none.
- A proportion test: building the well list report's rows for 10,000 wells
  takes under a second here (3.2 s today), so the square cannot come back
  unnoticed.
- The check, on the test database at 30,000 wells: the report for the
  nearly-every-well user, which took 225 s, is timed again and recorded.

## 7. Left to the builder

- The switch-over point.
- Whether the lookup is a dictionary of lists or a `Lookup`.
- The names of the two new measurement lines.

## 8. No screens

Nothing anyone sees changes, so this stage has no mockups.

## 9. As built

- `ReportWorld` keeps a lookup from well to its completions; `CompletionsOf`
  answers from it.
- **The rule for reading is not the one in section 4.** Measured on a
  10,000-well tenant, reading wells and completions (seconds):

  | Wells the user sees | By the id list | Whole tenant, theirs kept |
  |---|---|---|
  | 100 | 0.04 | 1.7 |
  | 500 | 0.11 | 1.8 |
  | 1,000 | 0.36 | 2.1 |
  | 2,000 | 0.71 | 1.6 |
  | 3,000 | 1.37 | 1.37 |
  | 5,000 | 5.0 | 2.0 |
  | 9,975 | 19.4 | 1.5 |

  The id list grows about with the square of the wells seen; reading whole
  grows with the tenant. A switch on the count alone would make a user who
  sees 3,000 wells of a 100,000-well tenant slower than today. So the
  tenant is read whole only when the user sees more than 2,000 wells **and**
  at least a quarter of the tenant's wells (`ReportWorldOptions`). A user
  between those — many wells, a small share of a very large tenant — keeps
  the id list and is exactly as fast or slow as before. That case is still
  open.
- Both ways end in the same filter. A test runs all fifty reports for a
  limited user both ways and requires the same rows in the same order.
- Other places in the reports that ask by a list of well ids were not
  changed and not measured.

On the test database, 30,000 wells, the user limited to nearly every well:

| Asked | Before | After |
|---|---|---|
| The well list report | 225 s | 14.1 s |
| of which reading | not timed | 5.9 s |
| of which building rows | not timed | 0.5 s |

The route-of-40 user's report is unchanged at under a second. The well
list's first page (8.5 s here, 0.76 s on SQL Server) was not touched.

**Not known:** the figure on SQL Server. The owner's run of the check
gives it, with the report's two parts timed apart.

### The owner's run on SQL Server 2019, 30,000 wells

| Nearly every well | Before stage 23 | After |
|---|---|---|
| The well list report | 133.4 s | 14.9 s |
| of which reading | not timed | 5.9 s |
| of which building rows | not timed | 0.3 s |
| The well list, first page | 0.76 s | 0.71 s |

About 8.6 s of the 14.9 s was in neither part. Stage 25 found it.


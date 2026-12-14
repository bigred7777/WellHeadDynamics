# WellStrap stage 25: reports read without tracking

Parent design: `2026-12-07-wellstrap-design.md`. Follows stage 23.

## 1. Why

After stage 23 the owner's SQL Server run gave 14.9 s for the well list
report for a user limited to nearly every well of 30,000. Reading took
5.9 s and building the rows 0.3 s. About 8.6 s was in neither.

## 2. What was found

Measured on the test database at 10,000 wells, the same report, the same
user:

| How it was run | Seconds |
|---|---|
| Through the application service, as the screen does | 4.0 to 5.0 |
| The same code with the service's wrapping taken away | 1.6 |
| Through the service with ABP's auditing switched off | 1.5 |

The missing time is in ABP's auditing around the service call. Everything
a report reads is read as records the database library keeps watch on, in
case they are changed: about 60,000 of them at 10,000 wells, six for each
well. When the call ends, auditing has the library look through every
watched record for changes to write down. A report changes nothing, so
that whole pass finds nothing. Asked for by itself, the pass took 0.6 s
of it; the rest is auditing's own look through the same records.

## 3. Goals, and what this is not

- A report run does not pay to have its reading watched for changes.
- No report shows anything different.
- Auditing stays on, exactly as it is, for everything else. Switching it
  off was only a way of finding the cause.
- Not in this stage: other screens that read many records (none has been
  measured slow); the users stage 23 left on the id list.
- It would be a failure if something a report reads were later saved by
  the same request and the change were lost. Reports save nothing; a test
  holds that to be so for every report.

## 4. Approaches

- *Read everything a report reads without watching it (picked).* Every
  read a report makes goes through `ReportWorld` (its own reads, and the
  62 places reports call its `ListAsync` and `AllAsync`). Those three
  places change to the library's read-only way of reading. Nothing else in
  the product changes.
- *Leave reports out of auditing.* Removes the second look but not the
  first, and a report run would no longer be in the audit log.
- *Switch auditing's change-watching off for the whole product.* Loses
  the record of who changed what.

## 5. The design

`ReportWorld` reads through ABP's read-only repositories, which do not
watch what they read. The records are the same; they are only not kept
under watch. `CompletionsOf`, the filters and every report's arithmetic
are untouched.

## 6. Testing

- A run of every report leaves nothing under watch: after each of the
  fifty reports, for an unlimited and a limited user, the number of
  watched records is zero.
- The existing tests of every report's rows, and stage 23's same-rows-
  both-ways test, pass unchanged.
- A timing test: the well list report through the application service
  for 10,000 wells takes under 2.5 s here (4 to 5 s today).
- The SQL Server check needs no change: its "the well list report" line
  already goes through the service. On the test database at 30,000 wells
  it is run again and recorded beside 14.1 s.

## 7. No screens

Nothing anyone sees changes, so this stage has no mockups.

## 8. As built

- `ReportWorld` reads through read-only repositories.
- **More than the design said.** The first run of the new test named two
  reports that still left records under watch: the bit record and the
  regulatory dispositions report. They read through readers shared with
  the screens, not through `ReportWorld`. So the report runner also turns
  watching off around the whole of a report's run (ABP's own switch for
  this), which covers whatever a report calls. The readers themselves are
  unchanged and still watch what they read when a screen uses them.
- After each of the fifty reports, for an unlimited and a limited user,
  nothing more is under watch than before it ran.

On the test database, 30,000 wells, the user limited to nearly every well:

| Asked | Stage 23 | Now |
|---|---|---|
| The well list report | 14.1 s | 3.4 s |
| of which reading | 5.9 s | 3.0 s |
| of which building rows | 0.5 s | 0.2 s |

Reading is quicker too, because records that are not watched cost less to
read.

On the owner's SQL Server 2019, 30,000 wells, the same user: the report
went from 14.9 s to 3.0 s (reading 2.3 s, building rows 0.25 s), so
nothing is left unaccounted for. In that run the route-of-40 user's first
three lines were slower than in the run before (scope 0.72 to 1.27 s,
first page 0.59 to 1.32 s, report 1.16 to 1.65 s). They are the first
questions of a run and each is timed once, so whether that is a change or
the run's own variation is not known; this stage did not touch the scope
or the well list.


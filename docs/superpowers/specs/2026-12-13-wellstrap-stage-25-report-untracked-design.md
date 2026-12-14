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

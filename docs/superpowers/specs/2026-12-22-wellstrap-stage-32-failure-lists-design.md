# WellStrap stage 32: failure pick lists and two failure reports

Stage 31 (the automated build) was designed and set aside by the owner;
its number is kept for it.

## 1. Intent

When a well fails, people record what failed and why. Today both are
typed, so "rod part", "parted rod" and "rods parted" are three things,
and no report counts failures at all: what failed is only a column on
the Well events report. This stage makes both a pick from a list each
tenant keeps, and adds the two reports that picking makes possible:
what fails, and which wells keep failing.

Mockups: `docs/mockups/stage-32/`.

## 2. Goals, non-goals, anti-goals

Goals
- Two lists under Setup → Lists: **What failed** and **Failure causes**.
- A well event picks from them. Both stay optional.
- Text typed before this stage is kept, as list entries.
- Two new reports: **Failures** and **Failure frequency by well**.
- Demo data uses the lists.

Non-goals
- A failure "type" level, or lists that narrow one another (what failed
  limiting the causes offered).
- Joining two list entries into one.
- Grade, coating and size as lists.
- Picking a pumping unit inspection's inspector from service companies.
- Failure rates per equipment-year, run life of a pump or rod string.

Anti-goals
- Anything typed on an event being lost by the upgrade.
- Any name, wording or list entry taken from the research data. The
  starter entries are our own.
- A real equipment maker named anywhere.

## 3. Approaches considered

A. **Keep typing, and let reports group by the text** with some
   tidying (case, spaces). Cheapest. It does not solve the problem:
   different words for one thing still count apart.
B. **Two flat lists** (chosen). The lists already built for event
   reasons carry over whole: one table, one Setup screen, active and
   inactive, the in-use rule.
C. **Linked lists** as the research data had (category, type, item,
   part). More exact, but four picks per failure and a Setup screen for
   the links. The research data shows the deeper levels were thinly
   filled.

## 4. The lists

Two new kinds of the name-only list: `FailedItem` ("What failed") and
`FailureCause` ("Failure causes"). Everything the other name-only lists
do, they do: add, rename, order, make inactive, and refuse to delete an
entry an event uses.

Every tenant starts with:

- What failed: Rods, Rod coupling, Polished rod, Pump, Tubing, Tubing
  anchor, Packer, Wellhead, Flowline, Pumping unit, Motor, Electrical,
  Other.
- Failure causes: Corrosion, Wear, Fatigue, Sand or solids, Scale,
  Paraffin, Gas interference, Mechanical damage, Installation, Unknown.

They are added to existing tenants by the upgrade and to new tenants
when they are made, as the other starter lists are. A tenant that has
removed or renamed a starter entry does not get it back.

## 5. The event

- A well event has `WhatFailedId` and `FailureCauseId`, each empty or an
  entry of the right kind in the same tenant. Anything else is refused.
- An inactive entry cannot be picked for an event that does not already
  have it. An event that has it keeps it, and its dialog shows it marked
  "(no longer offered)".
- Depth stays a typed number.
- A drilling job has no failure, as now.
- Field entry (the narrower save) is unchanged: it has never carried
  what failed or the cause, and still does not.
- The Well events report and every screen that showed the typed text
  show the entry's name.

## 6. What was typed before

The two text columns stay in the database for this stage, unused by the
screens, and are emptied as they are converted. For each tenant, on
upgrade:

1. For each event with text and no pick: trim it, squeeze runs of
   spaces, and look for an entry of that kind with the same name,
   ignoring capitals.
2. If there is none, add one, named as typed (the first spelling met),
   **inactive**, so it is on the old events but not offered for new
   ones until the tenant says so.
3. Point the event at the entry and empty the text.

It is safe to run again: an event with a pick is left alone. It is done
in code by the upgrade command, for every tenant database, and not in
the schema change itself, so that it can be tested here; the schema
change only adds the two columns. Dropping the text columns is left to a
later stage, once this has run everywhere.

Text longer than a list entry's name may be is cut to fit, and the full
text is put at the front of the event's comments so nothing is lost.

## 7. The reports

A **failure** is a well event, not a drilling job, dated in the range,
with what failed or cause picked. Both reports take the usual filters
and show a user only the wells they may see.

**Failures.** Grouped by what failed, a line per cause: failures, wells
(different wells on that line), days down, job cost. A subtotal per
group and a total. An unpicked side shows as "(not given)". Wells is not
added up: the total is the number of wells with any failure. Days down
is the event's own downtime, to now if still down, as the Downtime
report works it out. Job cost is everything entered against the event,
and the column is there only for those who may see job costs.

**Failure frequency by well.** A line per well with at least one failure
in the range, most failures first, then by name: failures; per year
(failures × 365 ÷ days in the range, one decimal); the last failure's
date, what failed and cause; days since the one before (from the failure
before the last to the last, looking before the range if need be, blank
if there is none); days down. A well whose last two failures are under
90 days apart is marked.

That makes fifty-two reports.

## 8. Demo data

The demo's events pick from the starter lists, with enough repeats that
both reports show groups, a "(not given)", and at least one marked well.

## 9. Tests

- Lists: the two kinds seed for a new tenant and on upgrade; a removed
  starter entry stays removed; an entry in use cannot be deleted.
- Event: a pick of the wrong kind, of another tenant, or inactive-and-
  new is refused; an inactive entry already on the event is kept; a
  drilling job has none; field entry leaves both as they were.
- Conversion: three spellings differing only in capitals and spaces
  become one entry; text matching a starter entry uses it; new entries
  are inactive; running twice changes nothing; over-long text is cut
  and kept in comments; a dedicated tenant's database is converted;
  one tenant's text never makes an entry in another.
- Reports: counts, distinct wells, "(not given)", subtotals and total;
  job cost hidden without the permission; per-year arithmetic; days
  since the one before reaching before the range; the 90-day mark at 89
  and 90 days; only wells the user may see.
- Screens: the dialog offers active entries plus the event's own
  inactive one; Setup shows the two lists.

## 10. Left to the builder

Names of classes and routes; where the conversion hooks into the
upgrade; how the 90-day mark is carried to the print and workbook forms;
the exact sentences.

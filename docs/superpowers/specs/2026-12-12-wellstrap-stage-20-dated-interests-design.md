# WellStrap stage 20: dated interests

Date: 2026-12-12. Status: built; see section 16.
Mockups: `docs/mockups/stage-20/`.

## 1. Intent

A completion has one working interest, one net oil interest and one net
gas interest, with no date (stage 11). Net volumes and net targets are
worked out from them when asked, so when an owner's share changes, every
past net figure changes with it. Stage 11 left this for later because the
research data shows interests changing on only a handful of completions.
This stage closes it: a completion's interests become a dated history,
and each day's net uses the interests in force that day.

## 2. Goals, non-goals, anti-goals

Goals
- A dated history of the three interests on each completion.
- Each day's net volume and net target uses that day's interests.
- The interest listing can be run as of a date.
- After the upgrade every net figure reads exactly as it did before.

Non-goals
- Partners' interests in a well stay undated. They are for reference and
  enter no volume.
- Net figures are still not stored. Nothing is frozen at a close.
- No change to gross volumes, allocation or targets themselves.

Anti-goals
- A gap in a completion's history where a day has no interests although
  earlier and later days do.
- A changed interest silently rewriting figures someone has already
  reported, with no word on the screen that it will.

## 3. What the study of the research data showed

Interests sit on the completion and are copied into its dated history.
They changed over time on only a handful of completions. The research
data's interest listing runs for today or as of a date.

## 4. Decisions

1. The three interests are dated together as one set. Partners' interests
   are not dated.
2. The history is a list of entries, each with a date it applies from,
   until the next entry. No "to" date, so no gaps.
3. Each completion's present interests become its first entry, dated the
   completion's first record.
4. A day's net uses the interests in force that day.
5. An entry may be dated into a closed month. The dialog says so.
6. The interests are shown, recorded, corrected and deleted on the well's
   overview, with "Edit wells". They leave the "Edit completion" dialog.
7. The interest listing gains an "as of" date.
8. Demo data has a few completions whose interests changed.

## 5. Approaches

- **A history of entries each applying from a date (chosen).** The same
  shape as status and assignment, which people already know, and it cannot
  have a gap or an overlap.
- **Periods with a from and a to, like targets.** Lets a period be left
  out, which for ownership is a mistake, not a feature.
- **Store net beside each allocated volume.** Past figures would hold
  without a history, but a mistyped interest would be frozen into closed
  days. Rejected in stage 11 and still rejected.

## 6. The records

**Interest entry** (on one completion)

| Field | Notes |
|---|---|
| From | The first day it applies. Required. Not in the future. Unique in the completion. |
| Working interest | A fraction from 0 to 1. Optional. |
| Net oil interest | A fraction from 0 to 1. Optional. |
| Net gas interest | A fraction from 0 to 1. Optional. |
| Comment | Free text. Optional. |

An entry may have all three empty: it says that from that day the
interests are not known, and net is blank from then on.

The completion's three interest fields are removed. The interests "now"
are those of the entry in force today.

Before a completion's first entry, net is blank.

## 7. The arithmetic

Unchanged from stage 11 except for which interests are used:

- A day's net oil, gas and water use the entry in force on that day.
- A month's or a range's net is the sum of its days' net.
- A day's net target uses the same entry as that day's volume.
- "In force on a day" is the entry with the latest From on or before it.

`NetRules` keeps the per-day sums. A new reader gives, for a set of
completions, their entries in date order, and the interests on a day.
Every screen and report that works out net goes through it; none reads
interests any other way.

## 8. Who may do what

| | Needs |
|---|---|
| See interests and their history | View wells, and the well within the user's access |
| Record a change, correct, delete | Edit wells |

Deleting the only entry is allowed; the completion then has no interests.

## 9. The screens

**Well overview.** Each completion gets an "Interests" section under
status and assignment: the three interests in force today and since when,
and the history, newest first, with comments. With "Edit wells": "Record a
change of interest", and Correct and Delete on each entry. With no entry:
"No interests entered".

**Record a change of interest.** From (today), the three interests as
percentages, comments. If the completion's battery on that date is closed
through a day on or after From, a note says: gauging at {battery} is
closed through {date}; net figures for the closed days from {From} will
change; gross figures will not. Saving is not blocked.

**Correct.** The same fields for an existing entry, with the same note
when it applies. Its description says to use it when the entry was wrong,
and to record a change for a change of ownership.

**Completion dialogs.** "Edit completion" loses the three fields. "Add a
completion" keeps them and writes the completion's first entry, dated its
first record.

**Production.** The well's Production tab and the battery month show net
as now. Nothing is added to them.

## 10. The reports

- **Net and working interest listing.** Gains "As of" (today by default)
  and a "Since" column. Interests and status are those on the date.
- **Net production and production against targets.** Run as now. Each
  day's net uses that day's entry. Where a completion's interests changed
  inside the range, the interest column says "changed" with the date of
  the first change in the range; otherwise it shows the interest used.

## 11. Demo data

Three demo completions get a second entry about four months before the
end of the data, with lower interests and a comment. The demo's closed
months then include a change, so the closed-month note can be seen.

## 12. Upgrade

One migration: create the entries table; for every completion that has at
least one interest, insert an entry with those values dated the
completion's earliest assignment date; drop the three columns. The
down-migration puts back the columns from each completion's latest entry.

## 13. Tests that matter

- The reader: the entry in force on a day; before the first entry;
  between entries; an all-empty entry; several completions at once.
- Net over a range that crosses a change equals the sum of each part at
  its own interest, for volumes and for targets.
- The upgrade: a completion's net for any range is the same before and
  after (the migration test builds the old shape, migrates, and compares).
- Rules: future date refused; duplicate date refused; fractions outside 0
  to 1 refused; delete the only entry; access and permissions; the guard
  and the route table.
- The closed note: shown when the date falls in closed days, not shown
  otherwise.
- The listing as of a date before, on and after a change.
- React: the section for each mix of permissions; the dialogs send
  fractions for percentages typed; the note; the completion dialogs.

## 14. Left to the builder

- Whether the closed-through fact comes with the well overview or from a
  small call of its own.
- The exact wording in the reports' interest column.
- Whether the history table hides itself when there is a single entry.

## 15. Guide

A step in `docs/operations/first-run.md`: open a demo well whose interest
changed; see the two entries; compare the net of the months either side on
the Production tab; record a change dated into a closed month and read the
note; run the listing as of a date before the change.

## 16. As built

Built as designed, with these differences and additions.

- **The record** is `CompletionInterest`, a child of the completion like
  its status history, in the table `WsCompletionInterests` with one entry
  per completion per date.
- **The rule.** `InterestRules.On(entries, day)` is the one answer to "what
  were the interests that day". `NetRules.Period` takes each day's
  interests with the day. Its result also says which interests were known
  (as on the last day that had them) and how many counted days had one
  missing.
- **The upgrade.** The migration `DatedInterests` creates the table, runs
  one statement that makes each completion's first entry from the three
  old columns, then drops the columns. As scaffolded it dropped the columns
  first; it was reordered by hand. The first entry is dated the earliest
  day the completion has a record or an allocation for, so no day that had
  a net figure loses it. The statement lives in `InterestUpgradeSql` and a
  test runs it against a database put back into the old shape; only the
  database's expression for a new id (`NEWID()` on SQL Server) is not
  exercised by the tests. Back up before upgrading a database with data.
- **The way back** (the migration's Down) puts each completion's latest
  entry into the three columns. Earlier entries are lost by it.
- **The completion's three interest fields** are still sent with a well's
  overview, now meaning "in force today", with the history and the date
  beside them. They are read only when a completion is created, where
  they become its first entry dated its first record. On "Edit completion"
  they are ignored and the dialog no longer shows them.
- **Typing an interest.** The dialogs take fractions labelled "(0 to 1)",
  as every other interest field in the product does, not the percentages
  the mockup drew. The history and the reports show percentages.
- **A new change starts from the interests in force**, since a change
  usually moves one of the three.
- **Correcting a date** may move an entry before or after its neighbours;
  the dates decide the order.
- **Deleting an entry** takes "Edit wells". The last entry may be deleted.
- **The closed-days note** uses the battery, of those the completion has
  flowed to, whose gauging is closed furthest. It shows when the date
  typed is on or before that day. Saving is never blocked.
- **Production views.** The header of a well's production shows today's
  interests and, when they changed within the days shown, the date of the
  latest change. The battery month and the well's history use each day's
  interests.
- **Reports.** The listing is "as of" a date and shows the status and the
  interests on that date, with "Since". The two net reports have a date
  column "Interest changed": the first change within the days a line
  covers. Their percentage columns show what the line ended on.
- **Demo data.** Three completions on the battery whose gauging is closed
  go to 80% of their working interest from the first of the month four
  months back, with a comment. Demo completions still have no net gas
  interest, as before.

Not built: dated partner interests; storing net figures; a warning on
reports already printed.

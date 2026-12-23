# WellStrap stage 33: the Today page

## 1. Intent

Someone who looks after wells opens WellStrap in the morning to find out
what needs attention. Today the tenant's home page is an empty welcome,
and the answers are spread over six reports that have to be run one by
one. This stage makes the home page say it: what is down, what was not
gauged, what is overdue, what is falling short, what failed again.

Mockups: `docs/mockups/stage-33/`.

## 2. Goals, non-goals, anti-goals

Goals
- The tenant's home page becomes **Today**: six cards, each a count, the
  first five lines, and a way to the full list.
- Each person sees only the wells they may see, and only the cards for
  data they may see.
- Three limits a tenant keeps under Setup.

Non-goals
- Mailing it (the next stage), or a history of past mornings.
- Limits per lease or per well.
- Choosing or ordering the cards.
- Cost, or missing targets, as cards.
- Printing or a workbook: the reports the cards lead to do that.

Anti-goals
- A number on this page that disagrees with the report it leads to, for
  the same day and the same person.
- A count that includes a well the person may not see.
- A page that is slow enough that people stop opening it.

## 3. Approaches considered

A. **Links to the six reports, pre-filtered.** No new arithmetic, but
   it is still six clicks to learn that nothing is wrong.
B. **One page worked out live when opened** (chosen). One request; each
   card reuses the rule its report already uses.
C. **Worked out overnight and stored.** Fast to open and ready to mail,
   but stale by mid-morning, when the gauges come in, and it needs a
   scheduler the product does not have yet. The next stage can add the
   scheduler for mail without changing what the page shows.

## 4. The cards

"Today", "yesterday" and "now" are the tenant's, by its time zone. Each
card counts everything that qualifies among the wells the person may
see, and lists the first five.

| Card | Counts | Line | Order | Shown to those who may see |
|---|---|---|---|---|
| **Down now** | Wells with an open down time | Well · reason, days down to one decimal; marked "over N days" past the limit | Longest first | Wells |
| **No gauge yesterday** | Tanks and meters in use yesterday with no entry dated yesterday | Battery · the tanks and meters, and how many | Most missing first, then battery | Gauging |
| **Well tests overdue** | Producing wells whose last test is more than N days ago, or that have never been tested | Well, days since the last test or "never tested" | Never tested first, then longest | Gauging |
| **Under target** | Wells whose oil over the seven days ending yesterday is below target by more than N percent | Well, actual of target, percent under | Most under first | Production |
| **Pumping units due** | Units due an inspection on or before today | Well, date due, days over | Most overdue first | Wells |
| **Failed again** | Wells whose last failure is in the last 30 days and within 90 days of the one before | Well · what failed, cause; days after the one before | Most recent failure first | Wells |

Rules, each the one its report already uses:

- **Down now** is the events list's "down now". A well is marked when
  it has been down strictly longer than the limit.
- **No gauge yesterday** is the Missing gauges report for the single day
  yesterday. A battery belongs to the person if any of its wells does,
  as that report has it.
- **Well tests overdue.** A well is producing if its status today is of
  a producing class. Its last test is the latest over its completions.
  "More than N days" is by date. A well never tested counts from the
  day it is producing; there is no grace period.
- **Under target** is Production against target, gross, over the seven
  days ending yesterday, counting only days that have both an
  allocation and a target. A well with no such day, or a target of
  zero, is not counted. Percent under is (target − actual) ÷ target,
  rounded to a whole percent, and must be strictly more than the limit.
- **Pumping units due** is Pumping units due as of today.
- **Failed again** is Failure frequency by well's mark, for wells whose
  last failure is in the 30 days ending today.

A card the person may see is always shown; with nothing in it, it says
"Nothing to show." Above the cards: the date, when it was worked out,
and how many things across how many wells. Someone who may see none of
the cards gets the welcome as it is now. The host side is unchanged.

A line opens its well (or, for a gauge, its battery's gauging). "See
all" opens the events list for Down now and, for the others, the report
with its dates set to what the card used.

The top bar gains **Today** as its first item, for tenants.

## 5. The limits

Three whole numbers per tenant, under Setup → **Today's limits**:

| Limit | Default | Allowed |
|---|---|---|
| Days down before a well is marked | 7 | 1 to 365 |
| Days between well tests | 90 | 1 to 730 |
| Percent under target | 20 | 1 to 100 |

Read by anyone who may open Today; changed by those who may change
Setup. "Back to 7, 90 and 20" puts the defaults back. The 30 and 90
days of Failed again, and the seven days of Under target, are fixed.

## 6. How it is worked out

One request, `GET /api/app/today`, answers with the date, the moment, the
well count, the limits and the cards the person may see. Each card is
its count and at most five lines. Nothing is stored.

Each card reads only what it needs: open events; yesterday's gauges and
readings; the latest test per completion; seven days of allocations and
targets; the units standing and their last inspections; failures back
far enough to find the one before. None reads a whole history.

## 7. Tests

- Each card: what counts and what does not, at the edge of its limit
  (exactly N is not over); its order; five lines and the full count
  when there are more.
- Each card against its report: same day, same person, same number.
- A person limited to one route: only that route's wells in every card,
  and in the well count.
- Without the Gauging permission the two gauging cards are absent; the
  same for Production and Under target; with none, the welcome.
- The tenant's time zone decides "yesterday".
- Limits: defaults, saved values used by the cards, out-of-range values
  refused, only Setup's editors may save.
- Screens: the cards, the empty card, the marks, the links, the limits
  page.
- The demo data shows something in every card.

## 8. Limits of this stage

- It has not been timed on a large tenant. The SQL Server check project
  measures the reports at 30,000 wells; adding Today to it is small, but
  that project is only run by the owner.

## 9. Left to the builder

Names of classes and routes; how the rules are shared with the reports
(the rule moves to one place, the report and the card both call it); the
exact sentences.

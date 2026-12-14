# WellStrap stage 26: more ways to limit a user

Parent design: `2026-12-07-wellstrap-design.md`. Builds on stage 5 (access
restrictions) and stages 18 and 21 (how the scope is asked).

Mockups: `docs/mockups/stage-26/`.

## 1. Intent

Stage 5 lets an administrator limit a user to operators, leases, routes,
batteries, foremen and superintendents. It left out five ways the research
data also had: area office, engineer, well group, status and single well.
They are the less common ones, but they are how an operator limits an
engineer to their own wells, an office to its area, a contract crew to the
wells waiting on it, or anyone to a few wells named one by one.

## 2. Goals, non-goals, anti-goals

**Goals**

- An administrator can assign area offices, engineers, well groups,
  statuses and single wells, beside the six kinds there already.
- A limited user sees a well when any assignment of any kind reaches it.
- Everything stage 5 promised holds for the new kinds: lists, pages opened
  by address, entries, totals, reports, the note that tells a user they are
  limited, and the warning before a change that takes a well out of the
  user's own access.

**Non-goals**

- A way to narrow (route A but only status B). Kinds only ever add.
- Limits that follow history rather than today.
- Reaching a battery directly by any new kind.
- Changes to permissions, starter roles or demo data.

**Anti-goals**

- A new kind that some screen or report forgets.
- A user limited by status seeing every well because a status was deleted.
- The scope reading by the size of the tenant again.

## 3. What is there already

- `AccessKind` has six values; an assignment is a kind and a target id.
  `AccessScope` works out the wells and batteries a selection reaches, once
  per unit of work, with one question to the database for the kinds that
  are read from a completion's record in force today.
- A completion's dated history already holds its area office, engineer and
  status, each with an index of its own. The well group is on the well,
  with no index.
- When something assigned is deleted, `AccessCleaner` removes the
  assignments that point at it; the user stays limited.
- The research data: eleven kinds of grant in all, a union, matched on
  today's values, with a handful of users on these five between them.

## 4. Approaches

- *Five more values of the same kind, read the same way (picked).* Area
  office, engineer and status join the per-kind question on the record in
  force today. Well group and single well are read from the well. Nothing
  about how a limit is stored, kept per request or applied changes.
- *A general rule builder (any field, any value).* More than anyone asked
  for, and every screen's promise would have to be proved again for rules
  nobody can list.
- *Only the three that read like the existing ones, leaving status and
  single well.* Leaves the set unfinished for no saving worth having.

## 5. The design

**Kinds.** `AccessKind` gains `AreaOffice`, `Engineer`, `WellGroup`,
`Status` and `Well`. Existing values keep their numbers.

**Reach.** A limited user sees a well when:

- its lease or its lease's operator is assigned (as now);
- the record in force today of any of its completions names an assigned
  route, battery, foreman or superintendent (as now), or an assigned
  **area office**, **engineer** or **status**;
- its **well group** is assigned;
- the **well itself** is assigned.

Batteries are reached as now: assigned, on an assigned route, of an
assigned operator, or fed today by a well the user sees.

**Asking.** The three history kinds are three more branches of the one
united question stage 21 made. Well group is asked of the wells table,
which gets an index on the well group (one migration, an index only).
Single wells are the assigned ids themselves, checked to exist in this
tenant.

**Before saving.** The check that warns "the well will leave your access"
reads the well as it stands in memory. It gains the same five tests, so a
change of status, engineer, area office or well group that takes a well out
of the user's own access is warned about like a change of route.

**Deleting.** Deleting an area office, engineer, well group, status or well
removes the assignments that point at it, through `AccessCleaner`, as for
the other kinds. Nothing new is asked on screen.

**The Access dialog.** Under the six pickers, a section "More ways" with
four pickers like the others (area offices, engineers, well groups,
statuses) and, for single wells, a search box: type two letters or more of
a well's name or number, pick from up to twenty matches, and the chosen
wells are listed with a Remove beside each. The count of wells and
batteries reached is worked out by the server as now.

**Elsewhere on screen.** The Users list's Access column counts the new
kinds ("1 status, 3 wells"). A limited user's note names what is assigned
by kind; more than three wells are counted, not listed.

## 6. Testing

- For each new kind alone: a user limited by it sees exactly the wells it
  should, matched on today (a record dated tomorrow does not count; a well
  with two completions is seen if either matches), and the batteries those
  wells feed.
- Kinds add: a user with a route and a single well elsewhere sees both.
- The stage 18 reference test (the old scope method kept for comparison)
  is extended to the new kinds, so the fast scope and the plain one agree.
- The proportion tests: on 30,000 wells, a user limited to an engineer with
  40 wells, a status with 40 wells, and 25 single wells each read in
  proportion to what they see.
- The index test: the well-group question uses the new index.
- Every-service and every-report guards already run for a limited user;
  they are run for a user limited by each new kind as well.
- Leaving warning: each of the four changes that can take a well out.
- Deleting each kind of target removes its assignments and widens nothing.
- React: the dialog's new pickers and well search (add, already added,
  remove, fewer than two letters), the Access column, the note.
- The SQL Server check is not changed.

## 7. Left to the builder

- The exact wording of counts and the note.
- Whether the well search reuses the well list's own endpoint or has a
  small one of its own, so long as it is limited to this tenant and returns
  no more than twenty.
- Guide step wording.

# WellStrap stage 38: tenant export and removal

**Date:** 2026-12-30
**Status:** Picks approved by the owner on 2026-12-30. This document awaits approval.
**Mockups:** `docs/mockups/stage-38/`

## Why

The readiness review's row 14: a tenant can be switched off but not
removed or handed its data. A customer who leaves, or only asks, is
owed what they entered in a form they can read. A customer who has left
should not have their data sitting in the shared database for good, and
the owner should be able to take it out without writing SQL.

## What is there today

Read from the code, not yet run:

- Tenants can be created, activated and deactivated. A deactivated
  tenant cannot sign in; its data stays.
- The only code that deletes a tenant undoes a creation that failed
  partway. Nothing removes a tenant's data.
- A tenant's data is in about 70 tables of the product's own, plus the
  framework's tables for its users, roles, permissions and settings.
  It is in the shared database, or in the tenant's own.
- Conversations with support are kept in the host database, whatever
  the tenant's tier (stage 36).
- The product writes Excel workbooks already, for reports and for the
  import template.

## Goals

- **Export:** everything a tenant has entered, as one .zip of Excel
  workbooks that can be read without the product.
- The host side can export any tenant; a tenant's administrator can
  export their own.
- **Remove:** the host side can delete a deactivated tenant and all it
  entered, for good.
- Neither can silently miss a table that a later stage adds.

## Not in this stage

- Loading an export back in. It is for reading and keeping, not a
  backup to restore from.
- Exports made on a schedule, or mailed.
- A waiting period, an undo, or a recycle bin for removed tenants.
- Deleting a dedicated tenant's database itself.
- Removing one person's data from a tenant that stays.
- Building the export in the background for very large tenants (see
  "Size").

## Anti-goals

- An export with a password, a sign-in secret, or anyone's private
  messages in it.
- A removal that leaves some of the tenant's rows behind, or takes any
  of another tenant's.
- Removing the wrong tenant by a slip of the hand.
- A new table added next year that neither export nor removal knows
  about, with nobody told.

## Approaches

**1. Hand-written: a list of tables, each with its own export columns
and its own delete.** Gives the friendliest spreadsheets, with names in
place of ids. But it is 70 pieces to write and keep, and the day
someone adds a table and forgets the list, a removed tenant's rows stay
behind and nobody knows.

**2. Driven by what the database model says.** (Chosen.) The product
already describes every table to the framework. Export and removal both
walk that description: every table that belongs to a tenant is exported
with all its columns and emptied on removal, unless it is named in one
short list of things left out, each with its reason. A test fails when
a table is neither handled nor named. The price is plainer
spreadsheets: columns are the stored columns, and a row points at
another by its id.

**3. A database backup per tenant.** Not possible: shared tenants have
no database of their own, and the host gives no backup permission
(stage 30).

## The export

### What is in it

One .zip named `<tenant>-export-<date>.zip`, holding:

- `Read me.txt`: what this is, when it was made and for which
  organization, how the workbooks are laid out, how rows point at each
  other, and what was left out and why.
- A few workbooks by subject, so no one file is unwieldy: **Wells**
  (wells and everything in the hole), **Production** (tanks, meters,
  gauges, tickets, daily volumes, tests, allocations), **Events and
  drilling**, **Setup** (lists, codes, partners, interests, targets,
  settings), **People** (users, roles, who holds which role, what each
  permission is granted to, who is limited to what, scheduled mail),
  and **Support** (the tenant's people's conversations with support).
- In each workbook one sheet per table, named in plain words, with a
  heading row, one row per record, and every stored column. Dates are
  dates, numbers are numbers.
- Every row has its **Id**. A column that points at another record
  holds that record's Id, and the Read me says which sheet it is in.
  This is what lets someone rebuild the whole picture in a spreadsheet
  or load it into something else.

### What is left out, always

- Password hashes, security stamps, and any other sign-in secret.
- Sign-in tokens.
- Messages between two people of the tenant: private to those two
  (stage 36). The Read me says they exist and are left out.
- The framework's own logs of who changed what, if any are kept.

The list of what is left out is one place in the code, each entry with
its reason, and the Read me is written from it.

### Who can take one

- **Host side:** whoever can manage tenants, from an **Export** button
  on each row of Tenants. It works for an active or an inactive tenant.
- **In a tenant:** a new permission, **Download all data**
  (`WellStrap.DataExport`), on a new Setup page, **Download our data**.
  The tenant's administrator role gets it with the upgrade, as it gets
  every permission. No starter role gets it: the file holds everything,
  including the list of users, so it is for administrators.
  *(The approved pick said "the tenant's own administrator"; a
  permission of its own is how that is held to administrators without
  also handing it to anyone given Setup.)*
- Someone limited to certain routes, leases or batteries is refused,
  with a sentence saying why: the export is everything or nothing.

### Behaviour

- It changes nothing and can be taken as often as wanted.
- Each export is written to the log: who, which tenant, when, how many
  rows.
- An empty tenant exports sheets with headings and no rows.
- A table with more rows than a sheet holds (1,048,575) continues on a
  second sheet with the same name and "(2)".

## Removing a tenant

### Who and when

- Host side only, by whoever can manage tenants.
- Only a tenant that is **inactive**. The Remove button is not offered
  for an active one, and the service refuses it too.
- The dialog says what will go, offers the export, and keeps its button
  off until the tenant's name is typed exactly. The name is sent with
  the request and checked again on the server.

### What goes

Everything, in this order, so that nothing is left pointing at
something gone:

1. Every row the tenant owns in every table of its data: the product's
   tables and the framework's (users, roles, permission grants,
   settings, sign-in tokens of its users).
2. Its people's conversations with support, in the host database.
3. What the host keeps about the tenant: its settings, its profile, its
   connection string, and the tenant record itself.

After that the name is free to be used again.

- **A shared tenant:** steps 1 to 3 happen in one transaction in the
  shared database. If any part fails, nothing is removed.
- **A dedicated tenant:** step 1 happens in its own database, then
  steps 2 and 3 in the host's. If step 1 fails, nothing is removed. The
  database is left empty of the tenant's rows and is not dropped: the
  product has no permission to, and the result names the database so
  its owner can delete it at the database host.
- **A dedicated tenant whose database cannot be reached** (already
  deleted, or the server gone): removal stops and says so. The dialog
  then offers a second, separate tick, "Its database is gone; remove
  what the host keeps", which does steps 2 and 3 only.

### What is kept

No copy. One line in the log: who removed which tenant, when, and how
many rows from how many tables. The page shows the same after removing.

### Safety

- The rows to delete are chosen by the tenant's id and nothing else;
  the same walk of the model that the export uses says which tables.
- A test builds two tenants with data in every table, removes one, and
  checks table by table that none of its rows remain and every one of
  the other's does.

## Nothing missed: the guard

One test reads the database model and, for every table, requires
exactly one of:

- it belongs to a tenant, and so is exported and removed by the walk;
- it is named in the "left out of the export" list with a reason (it is
  still removed);
- it is named as the host's own, with a reason (the tenant list, the
  host's users, and the like);
- it hangs off a tenant's record without carrying the tenant's id
  itself, and is named with the record it hangs off, so both the export
  and the removal reach it that way.

A table added later that is none of these fails the test, with a
message saying what to decide.

## Size

- The export is built inside the one request and streamed to the
  browser.
- It is measured in this stage against the demo tenant and against a
  generated tenant several times its size: time, and memory used.
- If the larger one does not finish comfortably inside the host's
  request limit, the stage reports that plainly with the numbers.
  Building in the background and mailing a link is the known next step
  and is not built here.
- Removal is a handful of delete statements per table and is expected
  to be quick; it is measured against the same tenants.

## Permissions

- New, tenant side: `WellStrap.DataExport`, "Download all data".
- Host side: export and removal need the existing "manage tenants".

## Errors

- Remove on an active tenant: refused, "Deactivate the tenant first."
- The name typed does not match: refused, nothing removed.
- A tenant that is not there: not found.
- Export by a limited person: refused with its sentence.
- Export or removal failing partway: the sentence says nothing was
  changed (true for export always; true for removal by the transaction).

## Testing

- The guard above.
- Export: a tenant with data in every table; every table's rows are in
  the zip with their columns; no password hash, stamp or token appears
  anywhere in the file's text; person-to-person messages do not appear;
  another tenant's data does not appear; dedicated and shared alike;
  dates and numbers are typed cells; the Read me names what was left
  out.
- Removal: the two-tenant test above, for shared and dedicated; an
  active tenant refused; a wrong name refused; a failure partway leaves
  everything; an unreachable dedicated database stops it and the second
  tick finishes it; the name can be reused afterwards and the new
  tenant starts empty.
- Web tests for the buttons, the dialog's guard, the download, and the
  Setup page with and without the permission.

## Left to the builder

- How sheets are named from tables, and which workbook each goes in, as
  long as it is one list in one place and the guard covers it.
- The order tables are emptied in, as long as it comes from the model
  and not from a hand-kept list.
- The addresses of the calls.

## Guides

- `first-run.md`: a step that exports a tenant, opens the file, then
  deactivates and removes a throwaway tenant.
- `deploying-to-shared-hosting.md`: what an export is and is not (not a
  backup to restore), where a removed dedicated tenant's database is
  left, and that the upgrade gives the tenant administrator the new
  permission.
- `readiness-review.md`: row 14 closed, with what remains.

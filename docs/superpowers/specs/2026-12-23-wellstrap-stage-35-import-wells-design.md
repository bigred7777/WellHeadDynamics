# WellStrap stage 35: import wells from a spreadsheet

**Date:** 2026-12-23
**Status:** Picks approved by the owner on 2026-12-23. This document awaits approval.
**Mockups:** `docs/mockups/stage-35/`

## Why

A new organization has to enter every well before the product is of any
use to it, and each well needs an operator, a lease, a battery and a
status first. For a few hundred wells that is days of typing, and it is
the first thing a new customer meets. Most already keep a well list in
a spreadsheet.

## What it is

Under **Setup**, a page **Import wells**. The person downloads a
template, fills it in (or pastes their own list under its headings),
and chooses the file. The site checks it and writes nothing. When every
row is good, **Load** adds all of it at once.

## Goals

- Hundreds of wells in one sitting, with the operators, leases,
  batteries, fields, routes and foremen they name.
- Nothing is written until the person has seen what will be.
- A mistake in the file is told by row, in a sentence, before loading.
- Import can be run again as more wells are gathered: what is already
  there is left alone.

## Not in this stage

- Tanks, meters, well tests, past production, events, or anything else
  but wells. Each has rules of its own and is a later stage.
- Changing or removing wells that exist. Import only adds.
- A screen for matching someone's own headings to ours. The headings are
  the template's.
- `.xls`, `.csv` or pasted text. The file is `.xlsx`.
- An undo.

## What must not happen

- A half-loaded file.
- A typing slip quietly becoming a second operator or lease.
- A well loaded outside what the person may see, or by someone who may
  not add wells.
- One tenant's file touching another tenant.

## Approaches considered

1. **Excel file on our template, checked then loaded (chosen).** People
   already hold a spreadsheet; a template with headings fixes the
   meaning of each column; the check gives a place to show mistakes and
   new names before anything is written. Costs a template to keep in
   step with the columns.
2. **Paste rows into a grid on the page**, as survey stations and strap
   tables are entered now. Good for twenty rows of four numbers. For
   hundreds of rows of twenty columns, with names that must match, the
   page becomes a worse spreadsheet.
3. **Any file, with a screen to map its columns.** The most welcoming,
   and several times the work; the mapping screen is where such features
   go wrong. The template's headings do the same job for the price of a
   copy and paste.

## The template

`GET` gives an `.xlsx` with three sheets.

- **Wells**: the headings in row 1, and one example row in row 2. The
  example row is known by its operator, "Example Operator (delete this
  row)", and is not loaded while it still says that.
- **Lists**: the organization's statuses, classes and lift types at the
  moment of download.
- **How to fill this in**: the rules below, in a few lines.

### Columns

| Heading | Needed | What it is |
|---|---|---|
| Operator | yes | By name. Added if new. |
| Lease | yes | By name, under that operator. Added if new. |
| Well number | yes | Text, as on the well's page. |
| Status | yes | Must be one of the organization's statuses. |
| Status since | | A date. The day of the import when empty. |
| API number | | Text. |
| Battery | | By name. Added if new, under the operator of the first row that names it. |
| Field | | Added to the Fields list if new. |
| Route | | Added to the Routes list if new. |
| Foreman | | Added to the Foremen list if new. |
| Class | | Must be one of the organization's classes. |
| Lift type | | Must be one of the organization's lift types. |
| Spud date | | A date. |
| Total depth | | A number, 0 or more. |
| Latitude, Longitude | | Numbers in range; both or neither. |
| Working interest, Net oil interest, Net gas interest | | Percent, 0 to 100. |
| Regulatory id, Regulatory lease name, Regulatory well number | | Text. |
| Comments | | Text. |

Every length and range is the one the well's own page enforces.

### Reading the file

- The sheet named **Wells** is read; if there is none, the first sheet.
- Columns are found by heading, whatever their order. Headings are
  compared without regard to case, spaces or punctuation.
- A heading the import does not know is ignored and named on the check.
- A needed heading that is missing stops the check with one sentence.
- A row with nothing in it is skipped. Reading stops at the last row
  with anything in it.
- A date may be a spreadsheet date or text as `2026-06-15` or
  `6/15/2026`.
- Names match what is already there without regard to case or outer
  spaces. The spelling already there wins.
- Limits: `.xlsx`, 5 MB, 500 rows. Over either, the file is refused
  with a sentence. (First set at 2,000 rows. Measured while building, a
  load adds about 25 wells a second on the test database, since each
  well goes through everything the Add well page does; 2,000 would be a
  request of a minute and a half or more, which a shared host may cut
  off. A longer list is split into files.)

## The check

Choosing a file sends it and gets back, for the whole file:

- **Each row** as *good*, *wrong* (with every reason, as sentences) or
  *already here*.
- **Counts** of the three.
- **What would be added**: the operators, leases, batteries, fields,
  routes and foremen named in good rows that do not exist yet.
- **Look-alikes**: a new name within one letter of another name of the
  same kind, existing or new ("Juniper Partner" and "Juniper
  Partners"). A warning, not a refusal.
- **Ignored headings**.

A row is **already here** when a well exists with the same API number,
or with the same lease and well number. It will be left as it is.

A row is **wrong** when a needed cell is empty, a value is out of range
or not a date or number, a status, class or lift type is not one the
organization has, or the same well (by the rule above) appears on an
earlier row of the file, or its status would begin after today. A
lease is known by its operator and its name together, so the same name
under two operators is two leases. A battery is known by its name alone:
the product keeps battery names one to an organization, and a well may
be on any of them.

A name that is here but has been taken out of use (a battery, field,
route or foreman made inactive, or a status no longer offered) makes
the row wrong and says so: the product would refuse it on a new well.

The check writes nothing and keeps nothing: the file is not stored on
the server.

## The load

**Load** is offered only when no row is wrong. The page sends the same
file again with the word to load. The server checks it afresh, exactly
as before, and:

- if any row is now wrong (someone changed something in between), it
  loads nothing and answers with the new check;
- otherwise it adds everything in one piece of work: new operators,
  leases, batteries and list entries first, then each well with its
  first wellbore, first completion and first assignment, through the
  same rules that adding a well by hand goes through. If anything
  fails, nothing is kept.

Then it records the load and answers with the counts.

A battery that is new takes the operator of the first row that names
it.

## The record

One line per load: when, who, the file's name, how many wells, and how
many of each other thing were added, and how many rows were already
there. Shown on the page, newest first. Kept for good; it holds no row
of the file.

## Who

Someone who holds **Setup** and may **edit wells**, and whose account
is not limited to part of the organization. A limited person is told
why the page is not theirs. The host side has no such page.

## Parts

- **Reader**: an `.xlsx` stream to rows of text cells by heading. Knows
  nothing of wells. Refuses what is not a workbook, too big or too long.
- **Checker**: rows plus what the tenant has, to a verdict per row and
  the list of what would be added. Pure: given the same file and the
  same tenant it gives the same answer. This is where most tests are.
- **Loader**: a clean check to wells, through the existing managers.
- **Template writer**: the three sheets.
- **Service**: template, check, load, and the record; two tables are
  not needed, one is (`WsWellImports`).
- **Page**: Setup, **Import wells**, in its three steps.

## Errors the person sees

- "This is not an Excel workbook (.xlsx)."
- "The file is larger than 5 MB." / "The file has more than 500 rows
  of wells. Split it and load each part."
- "The sheet has no column headed Operator." (and the like)
- "The file has no rows of wells."
- Per row, as in the mockup.
- On load after a change: "Something changed since the file was
  checked. Nothing was added. Look at the rows below."

## Testing

- Reader: headings in any order and spelling; dates in each form; empty
  rows; not a workbook; limits.
- Checker: every reason a row can be wrong, each alone; already here by
  API number and by lease and number; the same well twice; new names
  listed once however often they occur; look-alikes; the untouched
  example row.
- Loader: everything in a clean file is there afterwards, and a well it
  made is the same as one made by hand with the same values; a failure
  part way leaves nothing; a second load of the same file adds nothing.
- Access: without Setup, without well editing, and limited, each
  refused; one tenant's load is not in another; a dedicated tenant's is
  in its own database.
- Page: the three steps; Load absent while a row is wrong; the record.

## Left to the builder

The wording of the third sheet, how many rows the check shows before
"show all", and how names one letter apart are found.

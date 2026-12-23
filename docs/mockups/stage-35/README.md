# Stage 35 mockups: import wells from a spreadsheet

Drawn before building. The design is
`docs/superpowers/specs/2026-12-23-wellstrap-stage-35-import-wells-design.md`.
All names and figures are fictional.

| Screen | Mockup | Picture |
|---|---|---|
| Import wells, under Setup: choosing the file, and what was loaded before | [import-wells.html](import-wells.html) | ![Import wells](images/import-wells.png) |
| Checking the file: rows that are wrong, what would be added, ready, and loaded | [import-check.html](import-check.html) | ![Checking the file](images/import-check.png) |
| The template | [import-template.html](import-template.html) | ![The template](images/import-template.png) |

What they are meant to settle:

- Wells come in from an Excel file built on a template the site hands out.
- Choosing a file checks it and writes nothing. Every row is good, wrong,
  or already here.
- While any row is wrong, nothing can be loaded. Load adds everything or
  nothing.
- Names that are not here yet (operators, leases, batteries, fields,
  routes, foremen) are added with the wells and listed first, so a typing
  slip shows before it becomes a second lease.
- Import only adds. It never changes or removes a well.

Where a built screen differs from its mockup, the built screen and its tests
are right and the mockup is history.

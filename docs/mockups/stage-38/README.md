# Stage 38 mockups: tenant export and removal

Drawn before building. The design is
`docs/superpowers/specs/2026-12-30-wellstrap-stage-38-tenant-export-removal-design.md`.
All names are fictional.

| Screen | Mockup | Picture |
|---|---|---|
| Tenants, with Export and Remove | [tenants-export.html](tenants-export.html) | ![Tenants](images/tenants-export.png) |
| Removing a tenant | [remove-dialog.html](remove-dialog.html) | ![Removing a tenant](images/remove-dialog.png) |
| Setup: Download our data | [download-our-data.html](download-our-data.html) | ![Download our data](images/download-our-data.png) |

What they are meant to settle:

- An export is one .zip of spreadsheets that can be read without the
  product. The host side can take one of any tenant; a tenant's own
  administrator can take their own.
- Removing is for a tenant that has already been deactivated, after
  typing its name, with the export offered first. It cannot be undone.
- A tenant with a database of its own is emptied and forgotten; the
  empty database is left for its owner to delete at the database host.

Where the built screen differs from a mockup, the built screen is right.

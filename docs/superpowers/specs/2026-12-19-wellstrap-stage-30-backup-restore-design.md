# WellStrap stage 30: backup and restore

Closes gap 5 of `docs/operations/readiness-review.md`: nothing says how
the databases are backed up, how one tenant is restored, or how the
encryption passphrase is kept with them.

## 1. Intent

Whoever looks after the site can take backups, knows everything a
restore needs, can restore the whole site or one dedicated tenant, and
can prove afterwards that the restore worked.

## 2. Goals, non-goals, anti-goals

Goals
- A guide, `docs/operations/backup-and-restore.md`, in numbered steps
  like the other operations guides.
- A check command that changes nothing and says whether a set of
  databases is whole and usable.
- A rehearsal script for a development machine with SQL Server, and a
  record in the guide of what was rehearsed and what was not.

Non-goals
- No backup feature in the product. Backups are SQL Server's own, made
  with the host's tools.
- No scheduling. The shared host offers a backup button and a restore
  button; whether it can schedule is not known.
- No extract of one shared tenant (that goes with gap 14).
- No screens, so no mockups.

Anti-goals
- A guide that reads as proved when it was not. Each part says whether
  it was rehearsed, and where.
- A check that prints or logs a connection string, a password or the
  passphrase.

## 3. Approaches considered

A. **Guide only.** Cheapest, but after a restore there is no way to
   know the passphrase matches or a tenant database was missed until a
   tenant's user meets an error.
B. **Guide and a check command** (chosen). The check is small, reuses
   what the upgrade command already knows (the list of tenants, how to
   read each connection string), and turns "I think it restored" into a
   list of OK and FAIL lines.
C. **Backups made by the product** (a page with a button, files kept by
   the site). Rejected: a shared host does not let the site's database
   login run `BACKUP DATABASE` to a place the site can read, and the
   host's own button already does it.

## 4. The check command

A second mode of the upgrade command:

```
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator -- --check
```

It never changes a database: no migration, no seeding, nothing created.
A central database that does not exist is a FAIL, not a reason to make
one.

For the central database, then each dedicated tenant in name order:

1. the stored connection string can be read with the current
   `StringEncryption:DefaultPassPhrase` (dedicated tenants only);
2. the database can be opened;
3. it has no pending migrations, and none this version does not know.

Output, in the same shape as the upgrade's:

```
OK   Host
OK   ded1
FAIL ded2: Its connection string could not be read with this encryption passphrase.
FAIL ded3: 2 schema changes have not been applied. Run the upgrade.
Shared tenants (in Host): 4
Back up: Host, ded1, ded2, ded3
```

- The first failed step for a database is reported; later steps for it
  are skipped. Other databases are still checked.
- Names only. Server names, logins and passwords are never printed; an
  error from SQL Server is masked as the upgrade already masks it.
- If the central database cannot be opened, the command stops there:
  the tenant list lives in it.
- A database at a newer version than the command says so ("was made by
  a newer version of WellStrap") rather than "pending".
- Exit code 0 when every line is OK, 1 otherwise. An argument the
  command does not know is refused with a sentence and exit code 2, so
  a mistyped `--chekc` cannot run an upgrade by accident.
- The same refusal to start on missing or repository secrets as the
  upgrade (`production-settings.md`). It does not ask for the host
  administrator's password: it seeds nothing.

`etc/scripts/upgrade-hosted-database.ps1` gains a `-Check` switch that
runs this mode against the hosted databases and skips the password
question.

## 5. The guide

1. **What to back up.** The central database and every dedicated tenant
   database; `--check` prints the list. Shared tenants are inside the
   central database.
2. **What to keep besides, and apart from the backups.** The encryption
   passphrase, the sign-in certificate file, its passphrase, the
   production settings file. What losing each costs. The cookie keys
   folder is not kept: losing it only signs people out. The log is not
   kept.
3. **Taking a backup on the shared host.** The control panel's backup
   button, per database; download the file off the host. Written in
   general terms: the owner has said the panel has a backup button and
   a restore button, and the exact pages were not seen.
4. **Taking a backup on your own SQL Server.** `BACKUP DATABASE … WITH
   CHECKSUM`, for a machine you run.
5. **How often, how long.** Recommended: daily, fourteen kept, one a
   month kept a year, one before every upgrade. Take all databases in
   one sitting with the site stopped or quiet, so they agree
   with each other.
6. **Restoring everything.** Stop the site (how, on the shared host),
   restore each database, put back the settings and certificate, run
   the check, run the upgrade if the check says changes are pending,
   start the site, sign in.
7. **Restoring one dedicated tenant.** Restore its database only; run
   the check. What is lost: that tenant's work since the backup. What
   to know: a tenant created after the central backup was taken is not
   in a restored central database, though its own database may still
   exist.
8. **A shared tenant cannot be restored alone.** Why, and the only
   route today: restore the central backup under another name and read
   from it by hand. Said plainly as a limit.
9. **Moving to another server** is the same as restoring everything,
   plus changing each dedicated tenant's connection string on the
   Tenants page if server names changed.
10. **What was rehearsed.**

`readiness-review.md`, `deploying-to-shared-hosting.md` (its "take a
backup first" line and its list of what is not covered) and the stage
table point to the new guide.

## 6. The rehearsal

**Dropped after the build, at the owner's word.** On the shared host a
backup or restore can only be made with the host's own button or its
paid service, so a script for a development machine's SQL Server would
not be run. It was removed unrun. What follows is what was designed.

`etc/scripts/rehearse-restore.ps1`, for a development machine with a
local SQL Server and a development database that has at least one
dedicated tenant. It:

1. backs up the central database and one dedicated tenant database to a
   temporary folder outside the repository;
2. restores both under new names ending `_Rehearsal`;
3. runs `--check` against the central copy;
4. drops the two copies and removes the files, whether or not it
   worked.

It touches only databases whose names end `_Rehearsal`, and refuses to
run if such databases already exist. The check in step 3 follows the
tenant's stored connection string, which still names the original
tenant database; the script says so. Proving the passphrase and the
central copy is what it is for.

I have no SQL Server and no PowerShell, so I cannot run this script.
The owner runs it and pastes the result; the guide records that result,
or says the rehearsal has not been done.

## 7. Tests

- The check, on SQLite as the tenancy tests run: all OK; a dedicated
  tenant whose connection string was encrypted with another passphrase;
  a tenant database that does not exist (and is not created); a
  database with a pending migration; nothing is written (row counts and
  migration history unchanged); no connection string in the output.
- The command line: `--check` runs the check and not the upgrade; an
  unknown argument is refused; no argument still upgrades.

## 8. Left to the builder

Class and method names; whether the check lives beside
`WellStrapDbMigrationService` or in it; the exact sentences, in the
guides' plain style.

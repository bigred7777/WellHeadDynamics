# Backing up and restoring

What to keep so that WellStrap can be put back after a loss, how to put
it back, and how to know it worked.

WellStrap does not make its own backups. They are SQL Server's, made
with whatever your host or your own server gives you. What WellStrap
adds is a **check** that looks at every database and changes none, to be
run after a restore.

Read section 10 first if you want to know how much of this has been
tried.

## 1. What to back up

- **The central database.** It holds the tenants themselves, every user
  of the host side, and all the data of every *shared* tenant.
- **Each dedicated tenant's own database.** One per tenant that was
  created with its own connection string.

The check prints the list by name (section 8):

    Back up: Host, acme, northfield

`Host` is the central database. Every other name is a dedicated tenant.
A shared tenant has no line: it is inside `Host`.

## 2. What to keep besides, and apart from the backups

A backup cannot be used without these. Keep them somewhere that is not
the host and not beside the backup files: a backup and its key together
is a gift to whoever finds them, and a host that is lost takes both.

| Keep | Without it |
|---|---|
| `StringEncryption:DefaultPassPhrase` | No dedicated tenant's connection string can be read from a restored central database, and none of those tenants can sign in. Each connection string would have to be given again on the Tenants page, by someone who knows them. There is no way to recover the passphrase. |
| The sign-in certificate file (`signin.pfx`) | A new one can be made (`production-settings.md`). Everyone is signed out once. Nothing else is lost. |
| The certificate's passphrase | As above: without it the file is useless and a new one is made. |
| Your `appsettings.Production.json` | It can be written again from `production-settings.md`, if you still have the values above and the database's connection string. |
| Each dedicated tenant's connection string, as you gave it | Only needed if the passphrase is lost, or the databases move to a server with another name (section 9). |

Not worth keeping: the `keys` folder (losing it signs everyone out
once) and `Logs`.

None of these belongs in the repository, in a message, or in a ticket
to the host.

## 3. Taking a backup on the shared host

On the shared host you cannot run a backup yourself: the database login
the site uses has no permission to, and neither have you from your own
machine. There are two ways, both the host's:

- **The backup button** in the control panel, beside a restore button,
  for each database. It is pressed by hand, each time.
- **The host's backup service**, which takes backups on a schedule. It
  is paid for separately.

So "daily" (section 5) means either someone presses the button every
day, or the service is bought. Choose on purpose: a routine nobody keeps
is no backup. Pressing the button weekly and before every upgrade, kept
to, is better than a daily plan that lapses.

These steps are written from that much, not from the pages themselves,
so the words on your screen will differ.

1. Run the check from your own machine and note the `Back up:` line:

       etc/scripts/upgrade-hosted-database.ps1 -Check

2. Choose a quiet time. A backup of one database is whole in itself, but
   two databases backed up minutes apart may disagree with each other:
   a tenant made in between is in one and not the other.
3. In the control panel, press the backup button for each database on
   the list.
4. **Download every backup file to somewhere that is not the host.** A
   backup that exists only on the host is lost with the host. If the
   panel does not let you download the file, ask the host how to get a
   copy; until you can, you have their backups and none of your own.
5. Name the files with the database and the date, and note which version
   of WellStrap was running (the commit you published).

Find out from the host, once: how long they keep a backup, whether they
take any on their own, and whether the restore button will take a file
you upload or only one of theirs. The answers decide how much of
section 5 you must do by hand.

## 4. Taking a backup on a SQL Server you run

For each database on the list:

    BACKUP DATABASE [WellStrap] TO DISK = N'D:\Backups\WellStrap-2026-12-19.bak'
        WITH CHECKSUM, INIT;

    RESTORE VERIFYONLY FROM DISK = N'D:\Backups\WellStrap-2026-12-19.bak'
        WITH CHECKSUM;

The second statement reads the file back and says whether it is whole.
Copy the files off the machine.

## 5. How often, and how long to keep them

These are recommendations. Nothing in WellStrap enforces them.

- **Daily**, at a quiet hour. What you can lose is whatever was entered
  since the last backup. On the shared host this is by hand or by the
  paid service (section 3).
- **Before every upgrade** (`deploying-to-shared-hosting.md`, "A later
  version"). A change to the database is not undone by publishing the
  earlier version.
- **Keep** fourteen daily backups, and one a month for a year.
- **Rehearse** a restore when you first set this up and after anything
  about the hosting changes. A backup that has never been restored is a
  hope.

## 6. Restoring everything

Use this after losing the host, or to go back to a known day.
Everything entered since the backups were taken is lost.

1. **Stop the site**, so nobody works in a database that is about to be
   replaced. On a Windows host, put a file named `app_offline.htm` in
   the site's folder (any words in it are shown to visitors); remove it
   to start the site again. Not tried on the shared host.
2. **Restore each database** from the same day's set, under the same
   name it had: the restore button on the shared host, or on your own
   server

       RESTORE DATABASE [WellStrap] FROM DISK = N'D:\Backups\WellStrap-2026-12-19.bak'
           WITH CHECKSUM, REPLACE;

   `REPLACE` overwrites the database of that name. Be sure of the name.
3. **Put back** `appsettings.Production.json` and `signin.pfx` beside
   the site's files if they were lost, with the same encryption
   passphrase as when the backup was taken.
4. **Check** (section 8). Go on only when you understand every line.
5. If the check says schema changes have not been applied, the backup is
   from an earlier version than the one installed. **Run the upgrade**:

       etc/scripts/upgrade-hosted-database.ps1

   If it says a database was made by a newer version, install that
   version of WellStrap instead. Nothing takes a database back a
   version.
6. **Start the site**, sign in to the host side, open Tenants, and sign
   in to one shared and one dedicated tenant.

## 7. Restoring one tenant

**A dedicated tenant** can be put back on its own.

1. Tell the tenant's people to stop work. On the host side's Tenants
   page, deactivate the tenant.
2. Restore that tenant's database only, under the same name.
3. Run the check. Its line must read `OK`.
4. Activate the tenant and have someone sign in.

The tenant loses what it entered since that backup. No other tenant is
touched. Two things to know:

- The tenant's users and their passwords are in its own database, so
  they go back to that day too.
- This is restoring a tenant's database while the central database
  stays as it is. The other way about is not safe: a dedicated tenant
  created *after* a central backup was taken is not in that central
  database once it is restored. Its own database still exists, but
  making the tenant again does not reconnect it: every row in it is
  marked as belonging to the tenant that was lost, and a tenant made
  again is a different one. WellStrap has no tool for this. So restore
  the central database only from a backup taken after the newest tenant
  was created, and take a backup straight after creating a dedicated
  tenant.

**A shared tenant cannot be restored alone.** Its rows are in the
central database among every other shared tenant's, and restoring that
database takes all of them, and the host side, back together. WellStrap
has no tool that takes one tenant's rows out of a backup. The only route
today is to restore the central backup **under another name**, beside
the live one, and read from it what was lost, re-entering it by hand
through the screens. A tenant for whom that is not good enough should be
a dedicated tenant.

## 8. The check

It looks at the central database and every dedicated tenant's database
and changes none of them. A database that is missing is reported, not
made.

Against the hosted databases, from your own machine, with your
production settings file:

    etc/scripts/upgrade-hosted-database.ps1 -Check

On a development machine:

    dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator -- --check

It asks for no password. It needs the central database's connection
string and the encryption passphrase, as the upgrade does.

    OK   Host
    OK   acme
    FAIL northfield: Its connection string could not be read with this encryption passphrase.
    FAIL ridge: 2 schema changes have not been applied. Run the upgrade.
    Shared tenants (in Host): 4
    Back up: Host, acme, northfield, ridge

| The line says | It means | Do |
|---|---|---|
| `OK` | The database is there, has WellStrap's tables, and is at this version. | Nothing. |
| The database does not exist or cannot be opened. | No database of that name where the connection string points, or it cannot be reached. | Restore it, or correct the tenant's connection string on the Tenants page. |
| The database is empty: it has none of WellStrap's tables. | The database was made but nothing was restored into it. | Restore into it. |
| Its connection string could not be read with this encryption passphrase. | The passphrase in the settings is not the one in use when the tenant was made. | Put the right passphrase in the settings. If it is lost for good, sign in to the host side: the Tenants page shows "Cannot be read with this encryption passphrase. Give it again." for that tenant, and its connection string can be given again there. |
| *n* schema changes have not been applied. Run the upgrade. | The database is from an earlier version. | Run the upgrade. |
| It was made by a newer version of WellStrap than this command. | The database is ahead of the installed version. | Install the newer version. |
| Anything else | What the database server said. A reason that mentions a password is not shown. | Read it; the full error is in the day's file under `Logs/`. |

If the central database cannot be looked at, no tenant is checked and
the list of what to back up is not printed: both come from it.

`OK` says the database can be used by this version. It does not say the
data in it is the data you wanted: only signing in and looking does.

The command ends with code 0 when every line is `OK` and 1 otherwise. A
word it does not know (`--chek`) is refused with code 2 and nothing is
opened, so a slip cannot run an upgrade where a check was meant.

## 9. Moving to another server

The same as restoring everything, with two additions:

- The central database's connection string in the settings file changes.
- Each dedicated tenant's stored connection string still names the old
  server. The check will say each "does not exist or cannot be opened".
  Sign in to the host side and give each tenant its new connection
  string on the Tenants page, then check again.

## 10. What has been tried

- **The check** is tested automatically against small file databases:
  a wrong passphrase, a missing database (and that it is not created),
  an empty one, one behind and one ahead, and that nothing is written.
- **Reading a database's version** is tested the same way.
- **On SQL Server, nothing has been run** by whoever wrote this: not the
  check, not the statements in sections 4 and 6.
- **The shared host's backup and restore buttons have not been tried**,
  nor `app_offline.htm` there. The proof that counts on the host is one
  restore by hand: press backup, then restore into a spare database (not
  the live one) if the plan has room for one, and run the check.
- **A rehearsal script** is provided for a development machine with its
  own SQL Server. It cannot be used against the shared host, where you
  have no permission to back up or restore by statement, and is no use
  if your development site connects to the hosted database. It needs a
  dedicated tenant to exist on that machine; create one on the Tenants
  page first, with a database name that does not end `_Rehearsal`.

      etc/scripts/rehearse-restore.ps1 -Central WellStrap -Tenant WellStrap_acme

  It backs up the central database and one dedicated tenant's (copy-only,
  so no routine of yours is disturbed), reads both files back, restores
  them under names ending `_Rehearsal`, runs the check against the
  restored central copy, then drops the copies and deletes the files. It
  will not restore to or drop any database whose name does not end
  `_Rehearsal`, and will not start if one of those names is taken. It
  signs in to SQL Server as you and handles no password. **It has not
  been run.** When it has, write the date and the result here.

  What it proves: both backups restore, the restored central database is
  at this version, and each tenant's connection string can be read. Each
  tenant's line is about that tenant's *original* database, because that
  is where the stored connection string points.

Until the rehearsal has passed and one backup has been restored on the
host, treat this guide as a plan.

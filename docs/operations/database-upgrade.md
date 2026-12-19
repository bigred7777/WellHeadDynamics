# Upgrading the databases

One command upgrades the central database and every dedicated tenant database.
Run it after deploying a new version of WellStrap, before starting the site.

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
```

Outside development the command must be given its secrets from outside and
refuses to start without them, or on the ones in the repository. See
`production-settings.md`.

## Where it connects

The central database's connection string is `ConnectionStrings:Default` in
`src/WellheadDynamics.WellStrap.DbMigrator/appsettings.json`. It must be the
same database the site uses.

Each dedicated tenant's connection string is read from the central database,
where it is stored encrypted. The command needs the same
`StringEncryption:DefaultPassPhrase` value as the site, or it cannot decrypt
them.

## What it does

1. Applies pending schema changes to the central database and seeds its
   default data. If this step fails, the command stops and no tenant database
   is touched.
2. For each dedicated tenant, applies pending schema changes to that tenant's
   database and seeds its default data. If one tenant's database fails, the
   failure is recorded and the command carries on with the next tenant.
3. Seeds default data for each shared tenant. Shared tenants live in the
   central database, so they have no line of their own in the output.

## Reading the output

The last lines of the output list one result per database:

```
OK   Host
OK   ded1
FAIL ded2: Cannot open database "WellStrap_ded2" requested by the login.
```

- `Host` is the central database. Every other name is a tenant.
- `OK` means the database is at the current schema.
- `FAIL` is followed by the reason. The full error is in
  the day's file under `Logs/` beside the command. A reason that mentions a password is not shown.

## Exit code

- `0`: every database was upgraded.
- `1`: at least one database failed. Fix the cause and run the command again.
  Running it again is safe; databases that are already current are left as
  they are.

## Checking without changing

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator -- --check
```

Looks at the central database and every dedicated tenant database and
changes none: nothing is upgraded, seeded or created. It prints the same
`OK` and `FAIL` lines, then how many shared tenants there are and the
list of databases a backup must hold. It needs no administrator password.
It is for after a restore; see `backup-and-restore.md`, which explains
each line.

A word the command does not know is refused with exit code 2 and no
database is opened.

## First run

The first run creates the central database. See `first-run.md`.

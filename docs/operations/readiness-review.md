# Readiness review: what running WellStrap for a first paying tenant needs

Written 14 December 2026, against `main` after stage 26. A study: nothing
was built or changed. Each line says what was looked at and how.

## What was done to find out

- Read the API host's start-up code, its settings files, the two
  Dockerfiles, `web.config`, the tenant creation code, and the guides in
  `docs/operations/`.
- Published the site (`dotnet publish -c Release`) three times: on a
  working copy with an earlier build in it, again straight after, and on a
  copy with the built web app removed.
- Started the published site with the environment set to Production.

Not done: nothing was deployed anywhere, no real domain or certificate was
used, and nothing was run against SQL Server.

## Must be done before a real tenant

Stage 27 closed gaps 1, 2, 3 and 7 here, and 8, 9 and 10 below, as far as
the product goes; see `production-settings.md`. What stage 27 could not
do is said in its design. Gap 11 was left to App Service's own default.

Stage 28 closed gap 6 as far as a guide goes: `deploying-to-shared-hosting.md`,
written after the owner put the site on a shared Windows host by hand.
The faults met on the way (a certificate that would not open without a
user profile, the web app's sign-in address, cookie keys lost at each
restart, plain http) are fixed in the product. The guide has not yet
been followed start to finish on a fresh account.

Stage 29 closed gap 4. The site sends the forgotten-password message
through a provider chosen by a setting: Twilio's mail service over its
web API, or any mail server. With neither it sends nothing and does not
offer the link. The host side's Email page shows what is set up and
sends a test. Sending through the real mail service was not tested when
it was built; the test button on the hosted site is that proof.

Stage 30 closed gap 5 as far as a guide and a check go:
`backup-and-restore.md` says what to back up, what to keep apart from
the backups, how to restore everything or one dedicated tenant, and that
a shared tenant cannot be restored alone. The upgrade command run with
`--check` looks at every database after a restore and changes none. No
restore has been rehearsed yet: the host's own backup and restore
buttons are still to be tried by the owner.

| # | Gap | What was seen |
|---|---|---|
| 1 | **The site does not start in Production.** | Started as Production it stops at once: the sign-in token certificate `openiddict.pfx` is not found. That is by design, but no guide says how to make one for production, where to put it, or how to supply its passphrase. The README's instruction is the framework template's and uses the development certificate. |
| 2 | **Secrets in the public repository are the only values there are.** | The guide already says so ("Before anyone else uses it: secrets") and names the four. There is no production settings file, no example of supplying them, and the README repeats the certificate passphrase. Nothing stops a deployment from running on them. |
| 3 | **The host administrator's first password is a known one.** | Every new database gets `admin` with the documented default, and a script on the development sign-in page fills it in. Nothing forces a change. |
| 4 | **Email is not set up.** | A development build sends no mail at all. A release build uses the framework's mail sender with no server configured. The sign-in page links to "Forgot password", which needs mail. There are no mail settings and no guide. |
| 5 | **No backup or restore procedure.** | Nothing in the guides says how the central database and each dedicated tenant database are backed up, how one tenant is restored, or how the encryption passphrase is kept with them (without it, stored connection strings cannot be read). |
| 6 | **No way to put it on a server is written down.** | There is a Dockerfile (built on the SDK image, serving plain HTTP on port 80) and a `web.config`, both from the template. No guide covers a host name, HTTPS, the wildcard address each tenant signs in on (`{tenant}.your-domain`), or what must change in settings (`App:SelfUrl`, `AuthServer:Authority`, `App:TenantDomainFormat`, the sign-in client's address, which is seeded into the database). |
| 7 | **Publishing fails on a machine that has built before.** | `dotnet publish` failed the first time with "No file exists for the asset … wwwroot/app/assets/…css": the web app is rebuilt during publish and the old files the build had listed are gone. Run again, it passed; on a copy with no earlier build it passed first time. A build server starting clean would not see it; a developer's machine does. |

## Should be done soon after

| # | Gap | What was seen |
|---|---|---|
| 8 | The API's Swagger page is served in every environment. | It is added without regard to the environment. It lists every call; calls still need sign-in. |
| 9 | Personal details are written to the log by default. | `App:DisablePII` is false, which turns on full detail in sign-in errors. |
| 10 | The log is one file that grows for ever. | `Logs/logs.txt` with no daily file and no limit. The owner's own is already several megabytes. |
| 11 | Where sign-in cookie keys are kept is not set. | The framework default is used. On some hosts those keys do not survive a restart, which signs everyone out and breaks open forms. Not tried. |
| 12 | Nothing watches the site. | There is a health address, and telemetry when Aspire starts it. No alerting, and no guide to sending telemetry anywhere in production. |
| 13 | No automated build. | No workflow in the repository runs the tests or builds a release on a push. |
| 14 | A tenant can be switched off but not removed or handed its data. | Activate and deactivate exist. Deleting a tenant, exporting its data, and dropping a dedicated database are not built. |
| 15 | ~~No limit on sign-in attempts or request rates was found set.~~ Closed in stage 37, with one thing left. | Five wrong passwords lock an account for five minutes, set by the product and tested; an administrator sees and ends a lock under Users; the sign-in page says the same for a wrong password, an unknown name and a locked account; one network address is held to 20 sign-in tries a minute. **Left:** which address the host shows the site for a visitor is not known. The hosting guide has the check, and says to turn the limit by address off if every visitor shows the same one. Requests other than signing in have no rate limit. |
| 16 | Nobody has used the screens on SQL Server. | The owner's browser run of the guide is still to do. |
| 17 | Scheduled mail is sent only while the site is running. | Stage 34 sends it from inside the site every five minutes. A shared host stops an idle site, so the site must be kept awake by a request to `/health-status` every ten minutes (step 9 of the hosting guide). Whether the host offers such a task was not found out. It also assumes one running copy of the site. |

## Already in place

- One command upgrades the central database and every dedicated tenant
  database and reports each (`docs/operations/database-upgrade.md`).
- Creating a tenant, shared or dedicated, with its first administrator, and
  testing a dedicated connection string first.
- A tenant is chosen only by the signed-in user or the subdomain.
- Self-registration is off.
- A health address; an error page outside development; forwarded-header
  handling for running behind a proxy.
- Publishing builds the web app into the site.
- The migrations and three stages of speed work proved on SQL Server 2019.

## Suggested order

1. **A production settings stage** (1, 2, 3, 9, 10, 11): make the site start
   in Production from values supplied from outside, refuse to start on the
   repository's known secrets, make the first administrator's password
   something chosen, and set the log and key storage.
2. **A deployment guide, proved by doing it once** (6, 7, 8): one target of
   the owner's choosing, written as numbered steps like the first-run guide,
   and the publish fault fixed.
3. **Email** (4).
4. **Backup and restore, rehearsed** (5).
5. **An automated build** (13).
6. Then 12, 14 and 15 as they are wanted.

The first decision is the owner's and shapes 1 and 2: **where will it
run?** A Windows server with IIS, a Linux server or container, or a cloud
service each change what those two stages write down.

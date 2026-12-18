# WellStrap stage 28: putting it on shared Windows hosting

Parent design: `2026-12-07-wellstrap-design.md`. Follows the readiness
review (gap 6) and stage 27. It replaces an earlier design for another
kind of hosting, which was never built: the owner chose a shared Windows
host and has since put the site there by hand.

## 1. Intent

The site now runs on a shared Windows host. Getting it there took a week
of reading logs: a certificate that would not open, browser files a
version apart from the server, a sign-in address left over from a
developer's machine, keys lost at every restart. Each fault has been
fixed in the product. What is missing is the written path, so that the
next deployment, by the owner or anyone else, takes an hour and not a
week.

## 2. What this stage is, and is not

A guide, one script, one small product change and two pieces of
housekeeping.

**Goals**

- Following the guide once, on a fresh hosting account, ends with the
  host administrator signed in at the site's address.
- The upgrade command can be run against the hosted database with one
  command that asks for what it needs and leaves nothing behind.
- A day's log holds what happened, not thousands of lines about the
  site asking after its own health.
- Every log message the owner met during the first deployment is in the
  guide with what it means and what to do.

**Non-goals**

- Email, backups, an automated build, more than one server.
- Letting a tenant be chosen without its own address. Tenants on this
  kind of host need a subdomain each (section 5); changing that is a
  stage of its own.
- A publish profile in the repository. It would carry the hosting
  account's login.
- Anything that resets a demo tenant on a schedule.

**Anti-goals**

- A step that asks for a secret to be pasted into chat, a commit or a
  file that is committed.
- A guide that names a control panel's buttons as if every host had
  them. Steps particular to one host are in a marked section.
- A guide that reads as proved where it is not (section 8).

## 3. What was learned on the host

These are facts from the owner's deployment, each now handled by the
product unless it says otherwise.

| What happened | Why | Now |
|---|---|---|
| Site refused to start, naming settings | Stage 27's check | Guide lists the settings file to write |
| Certificate "could not be opened" | No user profile on the host; private key had nowhere to go | Opened in ways that need no profile; real reason reported |
| Sign-in page failed looking for a script | Server packages and browser files a version apart | Both pinned to the same version; guide says to run `abp install-libs` after changing either |
| Site stopped: assembly not found | A package update added a direct reference that displaced a file another package needs | Removed; guide warns about updating packages wholesale |
| `redirect_uri` not valid | Database listed a developer's address | Site corrects it at start |
| Opened over http: endless requests | No redirect; web app retried without pause | Redirect to https; web app tries once |
| "Antiforgery token could not be decrypted" | Keys in memory only, lost at every restart | Kept in a `keys` folder beside the site |
| Tenant address refused on a developer's machine | Newer framework accepts a tenant only under a listed address | Tenants' parent address listed too |

Still true of the host and not the product's to fix:

- The site restarts when idle. The first request after that takes
  several seconds.
- The host sometimes gives the site a user profile and sometimes not.
  The product no longer depends on it.
- The database is reached over the network from the owner's machine as
  well as from the site, which is how the upgrade command runs.

## 4. Approaches

**A. A guide only.** Cheapest. But the upgrade command's six manual
lines were where the first deployment stuck, and a guide that repeats
them will stick the next person in the same place.

**B. A guide, plus a script for the upgrade command, plus quieter logs
(chosen).** The script removes the one step that failed in practice.
The log change makes the guide's "read the log" advice usable: most of
every log sent during the first deployment was the health question.

**C. Scripted deployment end to end.** Publishing and uploading by
script needs the hosting login on the command line or in a file, and
hosts differ in how they take uploads. Not yet.

## 5. The guide

`docs/operations/deploying-to-shared-hosting.md`, linked from the README
and from `production-settings.md`. Written for shared Windows hosting
running IIS; a final section, marked as particular to the owner's host,
names where each thing is in that control panel.

In order:

1. **What you need.** A hosting plan with the framework version the
   site is built for, one SQL Server database that accepts connections
   from outside, a subdomain with a certificate, and file upload.
2. **The database.** Create it empty in the control panel. Note the
   connection string.
3. **The sign-in certificate.** The PowerShell command from
   `production-settings.md`, and where to put the file.
4. **The settings file.** `appsettings.Production.json` beside the
   site's files: the five settings stage 27 checks, plus
   `App:TenantDomainFormat`. A full example with placeholders. It is
   ignored by git and must stay so.
5. **The upgrade command.** Section 6's script.
6. **Publish and upload.** From Visual Studio or with `dotnet publish`.
   Leave files at the destination that are not in the build: the `keys`
   and `Logs` folders live there. Upload the settings file and the
   certificate once, by hand.
7. **First start.** Open the address. What the log should say, and the
   one warning to expect (the sign-in address being corrected).
8. **Sign in and change the administrator's password.**
9. **A tenant.** Section 5.1.
10. **A later version.** Publish and upload again; run the script first
    if the release notes say the database changed.
11. **When it goes wrong.** A table of every message in section 3, each
    with its meaning and its cure, and where the logs are.

### 5.1 Tenant addresses

A tenant is reached at its own address under the site's
(`<tenant>.app.<your-domain>`), over https. The host must send that
address to the site and hold a certificate for it. Two ways:

- **One at a time.** Add the subdomain to the site in the control panel
  and give it a certificate, for each tenant. Known to be possible on
  any host that allows subdomains.
- **A wildcard.** One wildcard subdomain and one wildcard certificate
  for `*.app.<your-domain>` cover every tenant. A wildcard certificate
  covers one level only, so one for `*.<your-domain>` does not do.
  Whether a host offers this is the host's to say; the guide says to
  ask.

A tenant with its own database needs that database made by hand in the
control panel first, and its connection string given when the tenant is
made. The plan's database limit is the limit on such tenants.

## 6. The script

`etc/scripts/upgrade-hosted-database.ps1`, PowerShell, run from the
repository folder on the owner's machine.

- Takes `-SettingsFile` (default: the host project's
  `appsettings.Production.json`).
- Publishes the upgrade command to a temporary folder outside the
  repository, copies the settings file there, asks for the host
  administrator's password without showing it, runs the command, and
  removes the folder whether or not the command succeeded.
- Passes the password as an environment variable for that one process.
  Nothing it is given is written to a file or printed.
- Stops with a plain sentence if the settings file is missing or the
  .NET SDK is not found. Otherwise the upgrade command's own refusals
  (stage 27) are what the owner sees.
- Ends by saying whether the command succeeded.

The web app's sign-in address is no longer the script's concern: the
site corrects it at start.

## 7. Product change and housekeeping

**Quieter logs.** The site asks itself about its health every ten
seconds and each time writes about eight lines at the level the daily
log keeps. Outside development, those lines are written at a lower
level, so the daily log does not keep them. A failed health answer is
still written. In development nothing changes.

How: Serilog level overrides for the handful of sources involved (the
health-check poller's HTTP client and the health endpoint's request
lines), set where the logger is built, in the host only. The exact
sources are settled in the plan from a captured log.

**`web.config`.** `stdoutLogEnabled` goes back to `false`. It was
turned on to find a start-up fault; left on, it writes a second log
that is never trimmed. The guide says how to turn it on for a day.

**`react/yarn.lock`.** Removed. The web app is built with npm and has a
`package-lock.json`; a second lock file can only drift.

## 8. How it is proved

- **Script.** Its checks that need no database (missing settings file,
  clean-up after a failure) are run here with PowerShell on Linux if it
  can be installed from the package registry; if not, the script is
  unproved from the build side and the report says so. Its real proof
  is the owner running it against the hosted database.
- **Quieter logs.** A test builds the logger as the site does outside
  development and shows a health request's lines are not kept while an
  ordinary request's and a failed health answer's are. By hand: the
  site run as Production for a minute, and the daily log read.
- **Guide.** Read against the owner's logs from the first deployment:
  every message met is in the table. It is not followed start to
  finish on a fresh account here; that proof is the next deployment.
  The guide says so at its head.

## 9. Left to the builder

- The names of the log sources to quieten.
- The wording of the guide's steps and the example settings file.
- Whether the script's temporary folder is under the system's temporary
  folder or beside the repository, so long as it is outside it.

## 10. Open, for the owner

- Whether the plan offers a wildcard subdomain with a wildcard
  certificate.
- How many SQL Server databases the plan allows.

The guide marks both "ask your host" until answered.

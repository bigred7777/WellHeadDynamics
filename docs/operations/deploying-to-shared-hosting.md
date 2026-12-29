# Putting the site on shared Windows hosting

This takes a fresh account on a shared Windows host (IIS, a control panel,
file upload, a SQL Server database) to a host administrator signed in at
the site's own address.

**How far this is proved.** The site has been put on such a host by its
owner, by hand, and every fault met on the way is fixed in the product
and listed under "When it goes wrong" below. These steps were written
afterwards from that deployment. They have not yet been followed start to
finish on a fresh account. The script in step 5 has not been run by its
author; its first run is yours.

The settings themselves, and why the site insists on them, are in
[`production-settings.md`](production-settings.md). This guide is the
order to do things in.

Throughout, `app.example.com` stands for the address you give the site.

## 1. What you need

- A hosting plan that runs **.NET 11** sites under IIS.
- **One SQL Server database** that accepts connections from outside the
  host, so the upgrade command can reach it from your own machine.
- **A subdomain for the site** (`app.example.com`) with a certificate, so
  it is served over https.
- A way to **upload files** to the site's folder: the host's file
  manager, FTP, or publishing from Visual Studio.
- On your own machine: this repository, the .NET 11 SDK, Node.js, the ABP
  command line (`abp`), and PowerShell.

For tenants, see step 10 before you choose a plan: each tenant needs its
own address under the site's.

## 2. The database

Create an empty SQL Server database in the control panel. Note its
connection string. Leave it empty: the upgrade command makes the tables.

## 3. The sign-in certificate

Sign-in tokens are signed with a certificate of your own. It is not the
certificate for the web address and needs no certificate authority. In
PowerShell on your own machine:

    $cert = New-SelfSignedCertificate -Subject "CN=WellStrap sign-in" `
        -KeyAlgorithm RSA -KeyLength 2048 `
        -KeyUsage DigitalSignature, KeyEncipherment `
        -NotAfter (Get-Date).AddYears(2) -CertStoreLocation Cert:\CurrentUser\My
    Export-PfxCertificate -Cert $cert -FilePath signin.pfx `
        -Password (Read-Host -AsSecureString "A passphrase for the file")

Keep `signin.pfx` and its passphrase. To check the two go together:

    Get-PfxCertificate -FilePath signin.pfx

It asks for the passphrase and prints the certificate if it is right.

## 4. The settings file

Make `appsettings.Production.json` beside the site's project
(`src/WellheadDynamics.WellStrap.HttpApi.Host/`). Git ignores a file of
that name there; keep it so, and never commit it.

    {
      "ConnectionStrings": {
        "Default": "<the connection string from step 2>"
      },
      "App": {
        "SelfUrl": "https://app.example.com",
        "TenantDomainFormat": "{0}.app.example.com"
      },
      "AuthServer": {
        "Authority": "https://app.example.com",
        "CertificatePath": "signin.pfx",
        "CertificatePassPhrase": "<the passphrase from step 3>"
      },
      "StringEncryption": {
        "DefaultPassPhrase": "<a long passphrase of your own; never change it afterwards>"
      }
    }

- In a JSON file a backslash or a double quote inside a value must be
  written with a backslash before it. A passphrase without either saves
  trouble.
- `CertificatePath` is taken from the site's folder, so `signin.pfx`
  means the file uploaded beside the site's own files.
- `StringEncryption:DefaultPassPhrase` seals values kept in the database.
  Change it later and those can no longer be read.

## 5. The upgrade command

This makes the tables and the host administrator. From the repository
folder, in PowerShell:

    etc/scripts/upgrade-hosted-database.ps1

It builds the upgrade command into a temporary folder, reads the settings
file from step 4, asks for **the host administrator's password** (choose
one now; it is not shown as you type), runs, and removes the folder. It
ends with one of:

- `The hosted database is up to date.`
- `The upgrade command stopped with an error (see above). Nothing was
  left behind.` The lines above it say why; see "When it goes wrong".

The password is asked for on every run and never changes one that
already exists. Give another settings file with `-SettingsFile`.

## 6. Publish and upload

**Browser files first, once.** In `src/WellheadDynamics.WellStrap.HttpApi.Host`
run `abp install-libs`. Run it again whenever the ABP packages change
version: the sign-in pages need browser files of the same version as the
server.

**Build.** Either publish the `HttpApi.Host` project from Visual Studio
to the host, or build a folder and upload it:

    dotnet publish src/WellheadDynamics.WellStrap.HttpApi.Host -c Release -o out/site

The web app is built into the site as part of this.

**Upload** the published files to the site's folder. Then, once, by
hand, put these two beside them:

- `appsettings.Production.json` from step 4
- `signin.pfx` from step 3

**Leave what is already there.** The site keeps two folders beside its
files: `keys` (the keys for sign-in cookies) and `Logs`. A publish that
removes files not in the new build deletes them. In Visual Studio leave
"Remove additional files at destination" unticked. Losing `keys` signs
everyone out once; nothing else is lost.

Do not put a publish profile in the repository: it carries your hosting
login.

## 7. First start

Open `https://app.example.com/`. The first request after a start takes
several seconds.

The day's log is `Logs/logs-<date>.txt` in the site's folder. A good
start reads:

    Starting WellheadDynamics.WellStrap.HttpApi.Host.
    Initialized all ABP modules.

Expect these two, and neither is a fault:

- `The database listed another address for the web app's sign-in. It now
  lists this site's own, https://app.example.com.` Written once, when
  the database was first made with another address.
- `No XML encryptor configured.` Written whenever the site makes a new
  cookie key, on the first start and every few months after. The keys
  in `keys` are not encrypted; see `production-settings.md`.

If the address shows an error page with no detail, or nothing at all,
the site did not start: go to "When it goes wrong".

## 8. Sign in

At `https://app.example.com/` sign in as `admin` with the password you
gave in step 5. This is the host side: it makes and manages tenants.

If the database was first made another way, with a password you did not
choose, change it now.

## 9. Mail

Without this the site runs, and nobody can recover a forgotten password
without an administrator. Do it before people other than you sign in.

1. Choose how mail is sent: Twilio's mail service (an API key), or a
   mailbox on a mail server. On shared hosting the mail service is the
   safer choice: hosts often close the ports a mail server is reached on.
2. With the mail service: make an API key that may send mail, and verify
   the from address or its domain with the service.
3. Add the `Email` settings to `appsettings.Production.json` on the host
   (the block is in `production-settings.md`, under "Mail") and restart
   the site.
4. Signed in as the host administrator, open **Email** and press **Send
   a test message**. Go on when it says the message was taken and it has
   arrived.

**Mail people schedule for themselves.** With mail set up, each person
in a tenant can have the Today page or a report mailed to them at an
hour they choose (**My mail**, from their name at the top right). The
site sends these itself, looking every five minutes at what has come
due. It can only do that **while it is running**, and a shared host
stops a site nobody has asked anything of for a while (twenty minutes is
usual). A site left to sleep overnight sends the six o'clock mail when
the first person opens it, marked "Sent late", or records it as missed
if that is more than twelve hours on.

To keep it awake, have something ask the site for
`https://app.example.com/health-status` every ten minutes, day and
night:

- the host's own scheduled task, if its control panel has one that can
  request a web address (look for "Scheduled Tasks" or "Cron Jobs"); or
- any outside service that checks a web address on a timer. A monitoring
  service does this and tells you when the site is down as well.

The address answers without signing in and changes nothing. Do not point
the task at a tenant's address or at a page that needs sign-in.

Run **one copy** of the site. Two copies against one database would
each send what is due. Mail scheduled by people is not sent while
`Email:Provider` is missing, or while a tenant has it switched off under
**Setup**, **Scheduled mail**; what passes meanwhile is not sent later.

### Who answers support

People in every tenant can write to support from **Messages**. What they
write is read and answered on the host side, under **Support**, by
anyone who holds the **Answer support** permission:

- the host administrator role has it;
- the upgrade command makes a host role named **Support** that holds
  only that. Give it to someone under **Users** on the host side and
  they can read and answer support, and reach nothing else: not
  **Tenants**, not **Email**.

Nothing tells a support person by mail that a question is waiting; the
count beside **Support** does, when the page is open. An answer is shown
to the person who asked as from support with a first name, taken from
the account's name, so give those accounts a name.

An open Messages or Support page asks the site what is new every few
seconds, and for its counts every half minute. That also keeps the site
awake while someone has one open, but it is no substitute for the
request every ten minutes above: at night nobody has a page open.

### Sign-in tries, and whose address the site sees

Two things slow down someone guessing passwords.

**The account lock.** Five wrong passwords in a row lock an account for
five minutes. It needs no setting. A tenant's administrator sees a
locked account under **Users** and can unlock it.

**The limit by network address.** One address may send the sign-in and
forgot-password forms 20 times a minute in all. The setting is
`SignIn:TriesPerMinutePerAddress` (in the host's settings as
`SignIn__TriesPerMinutePerAddress`): a whole number, and `0` turns the
limit off.

The limit is only as good as the address the site is shown. Some hosts
put their own front end between visitors and the site, and then every
visitor appears to come from the same address and would share one
allowance of 20 a minute. Check it once, after the first upload:

1. Open the log (`Logs/logs.txt`). Near the top of the latest start is
   the line "One network address may make 20 a minute of sign-in
   tries."
2. From your own connection, send the sign-in form with a wrong
   password more than 20 times inside a minute, until the page says to
   wait.
3. Read the log again. There is a line "A sign-in try from *address*
   was refused". Note the address.
4. Do the same from a different connection, such as a phone on mobile
   data and not on your Wi-Fi.
5. **Two different addresses:** the site sees visitors' own addresses
   and the limit is working as meant. **The same address both times, or
   an address that is not yours:** set
   `SignIn__TriesPerMinutePerAddress` to `0` and restart the site. The
   account lock still protects every account; only the limit by address
   is off. Tell whoever maintains the code which address was shown, so
   that reading the visitor's address from the host's front end can be
   added safely.

**The demo account.** The demo's `admin` password is printed on the
website, so anyone can lock that account for five minutes by typing
wrong passwords. If that becomes a nuisance, sign in to the demo tenant,
open **Users**, **Edit** `admin`, and untick **Locks after wrong passwords**. Do
that for the demo account only.

## 10. A tenant

A tenant is reached at its own address under the site's:
`https://<tenant>.app.example.com`. The host must send that address to
the site and hold a certificate for it. There are two ways, and which
your host offers is the host's to say.

- **One at a time.** For each tenant, add the subdomain
  `<tenant>.app.example.com` to the site in the control panel and give
  it a certificate.
- **A wildcard.** One wildcard subdomain `*.app.example.com` pointing at
  the site, and one wildcard certificate for `*.app.example.com`, cover
  every tenant. A wildcard certificate covers one level only: one for
  `*.example.com` does not cover `<tenant>.app.example.com`.

Then make the tenant in the site, signed in as the host administrator.
Its name is the first part of its address.

**A tenant with its own database.** Create the empty database in the
control panel first and give its connection string when you make the
tenant. The plan's limit on databases is the limit on such tenants.

## 11. A later version

1. Pull the new version.
2. Run step 5's script. It applies any change the new version makes to
   the database and does nothing when there is none, so run it whenever
   you are not sure.
3. If the ABP packages changed version, run `abp install-libs` again.
4. Publish and upload as in step 6. The settings file, the certificate,
   `keys` and `Logs` stay where they are.

To go back, publish the earlier version the same way. A database change
is not undone by this, so take a backup of the database before step 2
([`backup-and-restore.md`](backup-and-restore.md)).

Be wary of updating every package at once from the package manager. The
ABP packages must all be the same version as each other and as the
browser files, and a package added directly can displace a file another
package needs.

## 12. When it goes wrong

**Where to look.** `Logs/logs-<date>.txt` in the site's folder holds a
day; a fortnight is kept. Outside development the site's ten-second
question to itself about its health is not written there unless the
answer was a failure.

If the site stops before it can write that file, turn on the start-up
log for a day: in `web.config` in the site's folder set
`stdoutLogEnabled="true"`, restart the site, and read
`Logs/stdout_*.log`. Set it back to `false` afterwards; that log is
never trimmed.

| The log or the browser says | It means | Do this |
|---|---|---|
| `The site will not start outside development with these settings:` followed by one line for each | A setting from step 4 is missing, or still has the value from the public repository | Each line names its setting. Fix `appsettings.Production.json` on the host and restart |
| `… is still an address on this machine.` | `App:SelfUrl` or `AuthServer:Authority` is a `localhost` address | Set both to the site's https address |
| `The sign-in certificate file was not found: …` | `signin.pfx` is not where `AuthServer:CertificatePath` says | Upload it beside the site's files, or correct the path |
| `The sign-in certificate file … could not be opened. The system said: …` | What follows "The system said" tells which: a wrong passphrase, or a host with nowhere to keep the private key | About a password: check the passphrase, and its backslashes and quotes in the JSON. About a file not found or access denied: ask the host to turn on "Load User Profile" for the site's application pool |
| `… expired on …. Supply a new one.` | The sign-in certificate ran out | Make a new one (step 3) and upload it. Everyone signs in again |
| `Could not load file or assembly …` at start | A file of the build is missing on the host, or packages a version apart | Publish again and upload everything. If it persists, a package was changed on its own: see the warning in step 10 |
| `Could not find file '/libs/…'` on the sign-in or error page | Browser files a different version from the server packages | Run `abp install-libs`, publish and upload again |
| `… was not a valid redirect_uri for WellStrap_React` | The address in the browser is not the site's own, nor a tenant's under it | Open the site at exactly `App:SelfUrl`. For a tenant, the address must fit `App:TenantDomainFormat`. A database first made elsewhere is corrected when the site starts: restart it |
| `The antiforgery token could not be decrypted` | A form was on screen across a restart and the cookie keys were lost | Reload the page. If it keeps happening, look for the next line in this table |
| `The folder for the sign-in cookie keys, …, cannot be written to` | The site cannot write to `keys` beside its files | Give the site write access to that folder, or set `App:KeysFolder` to one it can write to |
| `The web app's sign-in address could not be checked against the database.` | The database could not be reached at start | Check the connection string, and that the database accepts the host's connections |
| The web app shows `Sign-in could not be started.` | The browser could not reach the sign-in server | Check the address begins with `https://` and press "Try again" |
| `Email:… is not set` or `Email:Provider must be SendGrid … or Smtp` at start | Mail was half set up | Finish the `Email` settings or take them all out; see "Mail" in `production-settings.md` |
| The sign-in page has no "Forgot password?" link | No way of sending mail is set up | Step 9 |
| **Email** page: `Not sent`, answered `401 …` or `535 …` | The key, or the user name and password, was refused | Check them in the settings file. A key must be one that may send mail |
| **Email** page: `Not sent`, answered `403 The from address does not match a verified Sender Identity` or `550 …` | It will not send from `Email:FromAddress` | Verify that address or its domain with the mail service, or use the mailbox's own address |
| **Email** page: `Not sent`, could not reach it | The host does not let the site make that connection, or the name or port is wrong | Check the name and port. For a mail server try the other usual port (587, 465, 2525), or use the mail service, which needs only https |
| `A forgotten-password message for … was not sent` in the log | A user asked for a link and it could not be sent; they were not told | The line says what was answered. Fix it as for the **Email** page's test |
| The site answers, but very slowly, once | It had been idle and the host had stopped it | Nothing, unless people have mail scheduled: then keep it awake as step 9 says |
| **My mail** shows "Sent late" or "Missed" most mornings | The site was stopped when the mail was due | Keep it awake: step 9 |
| **My mail** shows "Not sent" with what the mail service did | The same causes as the **Email** page's test | Send a test from the **Email** page and fix what it reports. The site tries each message once more an hour later |
| `Scheduled mail for … could not be run.` in the log, every five minutes | That tenant's database could not be read | For a tenant with its own database, check its connection string on the **Tenants** page; the other tenants' mail still goes |

## Where things usually are in a control panel

This part differs from host to host. On the kind of panel the first
deployment used:

- **The site's folder** is reached through a file manager, and the logs
  are under `Logs` (or `logs`) inside it.
- **Restarting the site** is called recycling.
- **Subdomains** are added from the list of sites, and each can be given
  a certificate there.
- **Databases** are made on their own page, which also shows the
  connection string. Connections from outside may need allowing.
- **Publishing from Visual Studio** uses settings the panel offers to
  download. Keep that file out of the repository.

## Not covered here

Backups and restoring them are in
[`backup-and-restore.md`](backup-and-restore.md). Building and
publishing automatically, and more than one server, are not covered. See
[`readiness-review.md`](readiness-review.md).

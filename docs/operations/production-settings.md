# Settings for running in production

On a developer's machine WellStrap runs from the values in its settings
files with no setup. Those files are in a public repository, so their
secrets are known to everyone. Anywhere else, the site and the upgrade
command must be given their secrets from outside, and **refuse to start**
until they are.

"Anywhere else" means any environment not named `Development`. A server
with no environment named is treated as production.

## What must be supplied

Each setting can be given as an environment variable: replace each colon
with two underscores. On Azure App Service these are the app's
**application settings** (Settings → Environment variables), and App
Service can fill one from Key Vault without the product knowing.

| Setting | As an environment variable | Who needs it | What it is |
|---|---|---|---|
| `ConnectionStrings:Default` | `ConnectionStrings__Default` | both | The central database. |
| `StringEncryption:DefaultPassPhrase` | `StringEncryption__DefaultPassPhrase` | both | Encrypts each dedicated tenant's connection string. |
| `AuthServer:CertificateThumbprint` | `AuthServer__CertificateThumbprint` | the site | The certificate that signs sign-in tokens, by its thumbprint. Or use the next two. |
| `AuthServer:CertificatePath` and `AuthServer:CertificatePassPhrase` | `AuthServer__CertificatePath`, `AuthServer__CertificatePassPhrase` | the site | The same certificate as a `.pfx` file and its passphrase. |
| `App:SelfUrl` | `App__SelfUrl` | the site | The address people reach the site on. |
| `AuthServer:Authority` | `AuthServer__Authority` | the site | The address sign-in tokens are issued from; normally the same. |
| `Seed:AdminPassword` | `Seed__AdminPassword` | the upgrade command | The password the host administrator is created with. |

Two rules about the encryption passphrase:

- The site and the upgrade command must be given the same value.
- Choose it before creating real tenants and never change it. Stored
  connection strings cannot be read with a different one.

About the administrator's password:

- It is used only when the administrator does not exist yet. Running the
  upgrade command again never changes a password.
- The upgrade command asks for it on every run outside development, even
  when the administrator already exists. Supply it each time.
- It may not be the password printed in the first-run guide.

One other setting will need changing on a real site and is not checked at
start-up: `App:TenantDomainFormat` (for example `{0}.app.your-domain`).
The web app's sign-in address needs no setting of its own; see "The web
app's sign-in address" below.

## The sign-in certificate

Sign-in tokens are signed and encrypted with a certificate of your own. It
is not the certificate that secures the web address, and it does not need
to come from a certificate authority.

Making one in PowerShell (not run as part of building this stage; a
certificate with the same two key usages, made another way, was):

    $cert = New-SelfSignedCertificate -Subject "CN=WellStrap sign-in" `
        -KeyAlgorithm RSA -KeyLength 2048 `
        -KeyUsage DigitalSignature, KeyEncipherment `
        -NotAfter (Get-Date).AddYears(2) -CertStoreLocation Cert:\CurrentUser\My
    $cert.Thumbprint
    Export-PfxCertificate -Cert $cert -FilePath signin.pfx `
        -Password (Read-Host -AsSecureString "A passphrase for the file")

**By thumbprint (Azure App Service on Windows).** Upload the `.pfx` to the
app's certificates, set the application setting `WEBSITE_LOAD_CERTIFICATES`
to its thumbprint so App Service puts it in the site's certificate store,
and set `AuthServer__CertificateThumbprint` to the same thumbprint. The
thumbprint may be pasted with spaces or in either case. This path has been
tested against a stand-in for the store; it has not been run on App
Service.

**By file (any host).** Put the `.pfx` somewhere the site can read and
that is not served to anyone, and set `AuthServer__CertificatePath` and
`AuthServer__CertificatePassPhrase`. With no path given the site looks for
`openiddict.pfx` in its own folder.

When the certificate is renewed, everyone signs in again.

**If the file "could not be opened".** The message repeats what the system
said, and there are two different causes:

- *About a password:* the passphrase in the settings is not the one the
  file was made with. In a JSON settings file a backslash or a double
  quote inside the passphrase must be written with a backslash before it.
  To check the file and passphrase on your own machine, run
  `Get-PfxCertificate -FilePath signin.pfx` and type the passphrase.
- *About a file not found, or access denied,* when the file is plainly
  there: Windows has nowhere to keep the certificate's private key for
  the site. This happens on shared hosting, where a site often runs with
  no user profile. The site tries three ways of opening the file, the
  first two of which need no profile; if all three fail, ask the host to
  turn on "Load User Profile" for the site's application pool.

## What a refusal looks like

    The site will not start outside development with these settings:
     - StringEncryption:DefaultPassPhrase still has the value from the public repository, which everyone knows. …
     - Neither AuthServer:CertificateThumbprint nor AuthServer:CertificatePath is set. …

Every problem is listed at once. A line names a setting and never shows a
value. The upgrade command prints the same and exits with code 1.

A certificate problem is reported a moment later, as the site starts:
"No certificate with the thumbprint … is in the current user's certificate
store", "has no private key", "expired on …", "could not be opened".

## What changes outside development

- The API's Swagger page is off. Set `App:Swagger` to `true` to turn it on;
  the calls themselves need signing in either way.
- Sign-in errors are logged without personal details, whatever
  `App:DisablePII` says.

## Logs

The site and the upgrade command each write a file a day,
`Logs/logs-YYYYMMDD.txt`, and keep fourteen. Both also write to the
console, which is what App Service's log stream shows.

## The web app's sign-in address

The database keeps the address the web app may sign in from. Each time
the site starts it compares that with its own address (`App:SelfUrl`) and
corrects the database when they differ, writing a warning to the log when
it does. So a database first made on another machine needs no extra step,
and moving the site to a new address needs only the new `App:SelfUrl`.

The site only corrects an entry that exists. Making it is still the
upgrade command's work, the first time a database is set up.

A tenant's address is accepted when it fits `App:TenantDomainFormat`
(for example `{0}.app.example.com`) and is a subdomain of an address the
database lists. When tenants hang from the site's own address, as in that
example, the one address covers both. When they hang from another, as on
a developer's machine (`localhost` for the site, `{0}.dev.localhost` for
tenants), the site lists that parent address too.

## The keys for sign-in cookies

The site seals sign-in cookies and form tokens with keys it makes itself.
Outside development it keeps them in a folder named `keys` beside the
site's files, so a restart does not sign everyone out or refuse a form
already on someone's screen. `App:KeysFolder` moves the folder; a path
that is not given in full is taken from the site's folder.

- The site must be able to write to the folder. If it cannot, it says so
  in the log at start-up and carries on with keys that last only until
  the next restart.
- The key files are not encrypted. Anyone who can read the site's
  settings file can read them, and no one else should be able to. The
  folder is outside what the site serves to browsers.
- Deleting the folder, or deploying in a way that removes files not in
  the new build, signs everyone out once. Nothing else is lost.
- More than one server running the same site must share the folder.

## Plain http visitors

When `App:SelfUrl` begins with `https://`, the site sends anyone who
arrives over plain http to the same address over https. Sign-in only
answers over https, so the web app opened over http could never sign
anyone in. The site's own health question (`/health-status`) is let
through, because the site asks it of itself over http.

Set `App:RedirectHttpToHttps` to `false` only when something in front of
the site already does this and passes requests on as http; otherwise the
two would send a visitor round in a circle.

## Running the upgrade command in production

Publish it and run the published program, with the settings above in its
environment:

    dotnet publish src/WellheadDynamics.WellStrap.DbMigrator -c Release -o out/upgrade
    dotnet out/upgrade/WellheadDynamics.WellStrap.DbMigrator.dll

Run from the source with `dotnet run`, it runs as Development and checks
nothing. That is for a developer's own database only.

On Windows, `etc/scripts/upgrade-hosted-database.ps1` does this in one
step from a production settings file: it publishes to a temporary folder,
asks for the host administrator's password, runs the command and removes
the folder.

## Not covered here

Putting the site on a server is in `deploying-to-shared-hosting.md`.
Email and backups are not covered yet; see `readiness-review.md` for what
is still to do.

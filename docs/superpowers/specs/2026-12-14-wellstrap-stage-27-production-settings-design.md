# WellStrap stage 27: settings for running in production

Parent design: `2026-12-07-wellstrap-design.md`. Follows the readiness
review, `docs/operations/readiness-review.md`, gaps 1, 2, 3, 7, 8, 9, 10
and 11. The owner will host on Azure App Service, on Windows.

## 1. Intent

Today the product runs only as a development site. Started as Production
it stops for want of a certificate nobody has said how to supply; its
secrets are the ones printed in a public repository; and the first
administrator of every database has a password anyone can read. This
stage makes the site and the upgrade command able to run in production
from values supplied from outside, and unwilling to run on the known ones.

## 2. Goals, non-goals, anti-goals

**Goals**

- The site and the upgrade command start in Production when given their
  secrets from outside, and say plainly which one is missing or still the
  repository's when not.
- The sign-in token certificate comes from outside the deployed files.
- The first administrator's password is chosen by whoever runs the upgrade
  command.
- Logs do not grow for ever and do not hold personal details.
- A release publishes first time on any machine.

**Non-goals**

- Deploying to Azure (stage 28), email, backups, an automated build.
- Azure Key Vault code. App Service can feed a setting from Key Vault
  without the product knowing.
- Changing how a developer runs the product. Development keeps working
  from the repository's values with no setup.

**Anti-goals**

- A check so strict that a developer's machine stops working.
- A message that prints a secret.
- A production site that starts on a secret from the repository because a
  setting was mistyped.

## 3. What is there

- Outside development the site looks for `openiddict.pfx` in its own
  folder and opens it with `AuthServer:CertificatePassPhrase`.
- `StringEncryption:DefaultPassPhrase` encrypts each dedicated tenant's
  connection string. The site and the upgrade command must share it.
- The upgrade command seeds `admin` with a password fixed in the code. A
  script on the sign-in page fills that password in; it is already added
  only in development.
- Swagger is added in every environment. `App:DisablePII` is false. The
  log is one file with no limit.
- Publishing rebuilds the web app into `wwwroot/app` after the build has
  already listed that folder's old files; the first publish on a machine
  that had built before fails on a file that is gone.
- On App Service the keys that protect sign-in cookies are kept in a
  folder every instance shares, so restarts and scaling out keep them. A
  swap between deployment slots does not carry them.

## 4. Approaches

- *A start-up check in the product, and settings read from the
  environment (picked).* One class knows which settings are secrets and
  what their repository values are. In Production it refuses to start on
  a missing one or a known one. Values arrive as environment variables,
  which is what App Service's application settings are.
- *A separate production settings file, kept out of the repository.*
  Still a file on a disk someone has to guard, and nothing would notice a
  forgotten value.
- *Read secrets from Key Vault in code.* Ties the product to one cloud,
  for something App Service already does from outside.

## 5. The design

**The check.** `ProductionSettings.Problems(configuration, environment)`
returns a list of plain sentences, empty when all is well. It is called
first thing by the site and by the upgrade command. Outside Production it
returns nothing. In Production it reports:

- `ConnectionStrings:Default` missing, or pointing at the repository's
  development value;
- `StringEncryption:DefaultPassPhrase` missing or the repository's;
- for the site: no sign-in certificate named (below), or
  `AuthServer:CertificatePassPhrase` still the repository's when a
  certificate file is used;
- for the site: `App:SelfUrl` or `AuthServer:Authority` still a
  `localhost` address;
- for the upgrade command: the administrator's password missing or the
  documented default (below).

Any problem stops the start with every sentence listed. A sentence names
the setting and what is wrong; it never shows a value. The known values
are compared by a fingerprint held in the code, so the check itself does
not repeat them.

**The sign-in certificate.** Two ways, tried in this order:

- `AuthServer:CertificateThumbprint` — found in the current user's
  certificate store. This is how App Service on Windows hands an uploaded
  certificate to a site.
- `AuthServer:CertificatePath` with `AuthServer:CertificatePassPhrase` —
  a file anywhere on disk, for other hosts. `openiddict.pfx` beside the
  site still works as the path's default, so nothing that runs today
  breaks.

A certificate that cannot be found, has no private key or has expired
stops the start with a sentence saying which.

**The first administrator.** The upgrade command reads
`Seed:AdminPassword`. In Production it is required and may not be the
documented default. In development it falls back to the default as now.
It is used only when the administrator does not yet exist; it never
changes an existing password. This applies to the host administrator;
a tenant's administrator already gets a password chosen when the tenant
is created.

**Logs.** A file per day, fourteen kept, plus the console (App Service's
log stream shows the console). Outside development `App:DisablePII` is
treated as true whatever the file says.

**Swagger.** Added in development. Elsewhere only when `App:Swagger` is
true.

**Cookie keys.** Left to App Service's own default. The deployment guide
will say not to swap deployment slots.

**Publishing.** The web app is built before the build lists the site's
static files, so a publish does not depend on what was in the folder.

**The guide.** A new `docs/operations/production-settings.md`: every
setting above, its App Service application-setting name (two underscores
for a colon), how to make the sign-in certificate, and what each refusal
means. The README's template paragraph on the certificate, with its
passphrase, is replaced by a pointer to it. The repository's development
values stay where they are; they are for development and are now refused
in production.

## 6. Testing

- `ProductionSettings.Problems`: nothing outside Production; in
  Production one sentence for each missing value and each repository
  value, for the site and for the upgrade command; no sentence contains a
  value; a full set of good values gives none.
- The certificate loader: by thumbprint (a certificate made in the test
  and put in the store, where the platform allows; otherwise that path is
  tested on the loader's own seam and said so), by path, missing, without
  a private key, expired.
- The administrator's password: required and not the default in
  Production; default in development; an existing administrator's
  password is not changed.
- Swagger answers in development, not in Production, and in Production
  with the setting.
- Publishing twice running from a folder that held an earlier build
  succeeds both times (run by hand here and recorded; it is a build
  matter, not a unit test).
- By hand here: the published site started as Production with nothing
  supplied (refuses, listing everything), with the repository's values
  (refuses), and with good values on a file database (starts, answers its
  health address). The existing suite passes unchanged, which is the
  proof development still works.
- Not possible here: Windows' certificate store as App Service fills it,
  and App Service itself. Those wait for stage 28 and the owner.

## 7. Left to the builder

- Names of classes, and the exact sentences.
- How the fingerprints of the known values are kept.
- Whether the daily log needs a size limit as well.

## 8. No screens

Nothing anyone signs in to changes, so this stage has no mockups.

## 9. As built

Different from the sections above:

- **"Good values on a file database" was not possible.** The site speaks
  only SQL Server. It was started as Production with good values and no
  database to reach: it passed the check, opened the certificate from a
  file, and listened; every request then failed for want of a database.
  So whether the Swagger page is gone over the wire in Production was not
  seen; the switch that decides it is tested by itself.
- **The upgrade command ran as Production on a developer's machine.** It
  had no launch profile, so `dotnet run` gave it no environment and the
  check would have refused every developer's upgrade. It now has one that
  names Development, as the site does. Run from source it is unchecked;
  the built or published command is checked. The guide says which to use
  where.
- **The publish fault** was that the project lists the web app's folder
  before the web app is rebuilt, and a wildcard cannot take away a file
  that is no longer on disk. The stale files are now taken out of the
  list by name. Publishing over an earlier build failed before this
  change and passes after it, twice running, and with no earlier build.
- The password's rule outside development lives in the check alone;
  reading the setting takes no environment.

Run here:

- The site, published, as Production with nothing supplied: five
  sentences and no start. With good values: started. No supplied secret
  appeared in what it printed.
- The upgrade command: by `dotnet run`, unchecked as intended; built, with
  nothing supplied, three sentences and exit; with good values, on to the
  database.

Not run, and the owner's or stage 28's to do:

- The certificate found by thumbprint in a real certificate store, and
  App Service putting it there. The loader was tested with a stand-in
  for the store.
- The PowerShell command in the guide that makes the certificate. A
  certificate with the same key usages, made with another tool, was
  loaded and used to start the site.
- Anything with a database, a real address or Azure.

Noticed and not changed: on Linux an unreachable database server is
reported by the upgrade command as "FAIL Host: Success", which is the
platform's own text for the error.


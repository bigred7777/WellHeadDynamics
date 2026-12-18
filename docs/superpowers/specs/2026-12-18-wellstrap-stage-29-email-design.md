# WellStrap stage 29: email for forgotten passwords

Parent design: `2026-12-07-wellstrap-design.md`. Closes gap 4 of the
readiness review. Mockups: `docs/mockups/stage-29/`.

## 1. Intent

The sign-in page offers "Forgot password?" and the site cannot send the
message that link promises. A development build throws mail away on
purpose; a release build tries a mail server that was never set. A user
who forgets a password waits for a message that never comes, and nobody
is told.

After this stage a site given a mail server sends that message, to the
right address, with a link that opens at the user's own address. A site
given none says so and does not offer the link.

## 2. Goals, non-goals, anti-goals

**Goals**

- A user with an email address on their account can choose a new
  password without an administrator.
- The host administrator can see whether mail is set up and prove it
  with a test message, and is told what the mail server answered.
- A site with no mail server behaves honestly: no link, a plain
  sentence, nothing pretended.

**Non-goals**

- Invitations, notices, reports by mail, confirming an address.
- A mail server for each tenant, or mail settings kept in the database
  with a screen to edit them.
- Queuing and retrying. One try, then the log.
- Any one mail company's own interface. SMTP only.

**Anti-goals**

- The page telling a stranger whether an address has an account.
- A password, a reset link or a whole message written to a production
  log.
- A link that opens on the host side for a tenant's user, where their
  account is not.
- The site refusing to start because mail is not set up. Mail is not
  needed to run.

## 3. What is there now

- `AbpEmailingModule` is in the domain module. In a debug build the
  sender is replaced by one that sends nothing. In a release build the
  framework's own sender reads a server from its settings store, where
  nothing was ever put.
- The account pages (sign in, forgot password, link sent, reset) are
  WellStrap's own Razor pages over the framework's page models.
- The framework builds the reset link from the "MVC" application
  address, which is set to `App:SelfUrl`. That is the host side's
  address whoever the user is.
- The framework's "forgot password" answers differently for an address
  it does not know.
- A reset token lasts a day.

## 4. Approaches

**A. Fill in the framework's mail settings.** Its settings store wants
the password encrypted with the string-encryption passphrase and offers
no screen in this product, so the owner would have to encrypt a value
by hand. It also leaves the link, the wording and the telling answer as
they are.

**B. WellStrap's own settings and message over the framework's sending
(chosen).** Mail settings sit with the other production settings and
are checked the same way. The framework's MailKit sender does the
talking to the server; WellStrap supplies where to send, what to say and
where the link points.

**C. Write the sending too.** Nothing gained over MailKit, and a
protocol to get wrong.

## 5. Settings

In the production settings file, or the environment, beside the others:

| Setting | What it is |
|---|---|
| `Email:Host` | The mail server's name. Mail is "set up" when this is given. |
| `Email:Port` | Its port. 587 when not given. |
| `Email:Security` | `Auto` (default: the usual choice for the port), `StartTls`, `SslOnConnect`, or `None`. |
| `Email:UserName` | What to sign in to the server as. May be empty for a server that asks for none. |
| `Email:Password` | Its password. |
| `Email:FromAddress` | The address messages come from. Required when mail is set up. |
| `Email:FromName` | The name shown beside it. "WellStrap" when not given. |

Stage 27's check gains three refusals, each only when `Email:Host` is
given: no `Email:FromAddress`; a `FromAddress` that is not an address; a
`UserName` with no `Password`. A half-set mail server is a mistake worth
stopping for. No `Email:Host` at all is not a problem and is not
mentioned.

`Email:Security = None` with a user name sends the password in the
clear. It is allowed, for a server on the same machine, and the Email
page says so in a warning line.

## 6. The forgotten-password path

1. **Sign-in page.** "Forgot password?" is shown only when mail is set
   up.
2. **Asking.** The page takes an address. Whatever happens next (no such
   account, an account with that address, a message that could not be
   sent) the user lands on the same page with the same words: "If that
   address has an account here, a message is on its way to it."
3. **Reached with no mail server.** No form. "This site cannot send
   mail, so it cannot send you a link. Ask your administrator to set a
   new password for you."
4. **The message.** Subject "Choose a new WellStrap password". HTML and
   plain text in one message. It greets the user by user name, names
   their organization (the site's name for a host-side user), carries
   one link, says it lasts 2 hours and works once, and says to ignore it
   if they did not ask. No pictures, no tracking.
5. **The link** opens the reset page at the user's own address: built
   from `App:TenantDomainFormat` with the tenant's name for a tenant's
   user, from `App:SelfUrl` for the host side.
6. **Tokens last 2 hours.** This is the framework's one lifespan for
   such tokens; nothing else in the product uses them.
7. **A link that no longer works** (used, or old) says so and offers to
   send another.
8. **Failure to send** is written to the log at Error with the address
   it was for and what the server said. Never the link, the message or
   the password.

A user with no email address on their account cannot use this path; an
administrator sets their password, as now.

## 7. The Email page

On the host side, a new "Email" item for whoever holds the permission to
manage tenants. It is not shown inside a tenant.

- **Set up:** the server, port and security in words, the user name, the
  from line, and "Set (not shown)" or "None" for the password. A line
  saying these come from the settings file.
- **Send a test message to <my address>.** Sends one message to the
  signed-in administrator's own address and says either that the server
  took it, or "Not sent", what the server said word for word, and what
  that usually means for the four usual faults: sign-in refused, the
  from address refused, could not connect, server not found.
- **No address on the administrator's own account:** the button is off
  and a line says to add one under Users.
- **Not set up:** a plain statement and where the settings are listed.

The page never shows or returns the password. The test message goes
only to the caller's own address: it cannot be pointed at anyone else.

API: `GET /api/app/email` (what the page shows) and
`POST /api/app/email/send-test`.

## 8. When mail is not set up, and in development

One sender is used when `Email:Host` is absent. It sends nothing. In
development it writes the message it would have sent to the log, link
included, so a developer can follow it. Outside development it writes
one line saying a message was not sent because mail is not set up, with
no part of the message. This replaces the debug-build switch.

## 9. How it is proved

- **The path:** host tests with a recording sender. A tenant's user and
  a host user each ask; one message each, to the right address, with a
  link at the right address; the link sets a new password; the old
  password no longer signs in. An unknown address, and a sender that
  throws, give the same page and no difference in the answer.
- **The message:** its two bodies are checked for the user name, the
  organization, the link, the 2 hours, and for holding nothing else
  that varies.
- **Tokens:** a link older than 2 hours is refused (the test clock moved
  on), and a used one.
- **Real sending:** tests against a small SMTP listener running inside
  the test: a message arrives as sent; a refused sign-in and a refused
  from address come back in the server's words; a closed port and an
  unknown name are told apart.
- **Settings:** the three refusals, and silence when no host is given.
- **The page:** React tests for each state in the mockup.
- **Not proved here:** delivery through a real mail service. That proof
  is the owner pressing "Send a test message" on the hosted site, and
  the guides say so.

## 10. Guides

`production-settings.md` gains the settings table and the refusals.
`deploying-to-shared-hosting.md` gains a step (make a mailbox in the
control panel, put its details in the settings file, press the test
button) and four rows in "When it goes wrong". The first-run guide says
where a developer finds the link in the log. The readiness review marks
gap 4.

## 11. Left to the builder

- The names of the classes, and how the framework's account emailer and
  forgot-password page model are replaced.
- The SMTP listener used in tests.
- The exact sentences for the four usual faults.

## 12. Open, for the owner

None. Which mailbox to send from is the owner's to choose when setting
the site up.

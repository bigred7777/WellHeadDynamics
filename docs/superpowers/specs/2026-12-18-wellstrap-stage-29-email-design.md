# WellStrap stage 29: email for forgotten passwords

Parent design: `2026-12-07-wellstrap-design.md`. Closes gap 4 of the
readiness review. Mockups: `docs/mockups/stage-29/`.

## 1. Intent

The sign-in page offers "Forgot password?" and the site cannot send the
message that link promises. A development build throws mail away on
purpose; a release build tries a mail server that was never set. A user
who forgets a password waits for a message that never comes, and nobody
is told.

After this stage a site given a way to send mail sends that message, to
the right address, with a link that opens at the user's own address. A
site given none says so and does not offer the link.

The owner's choice of sender is Twilio's mail service, SendGrid. It is
built as one provider behind a small interface, with an ordinary mail
server (SMTP) as a second, so that another can be put in its place by
settings and one class.

## 2. Goals, non-goals, anti-goals

**Goals**

- A user with an email address on their account can choose a new
  password without an administrator.
- The host administrator can see whether mail is set up and prove it
  with a test message, and is told what the mail server answered.
- A site with no way to send mail behaves honestly: no link, a plain
  sentence, nothing pretended.

**Non-goals**

- Invitations, notices, reports by mail, confirming an address.
- A mail server for each tenant, or mail settings kept in the database
  with a screen to edit them.
- Queuing and retrying. One try, then the log.
- Text messages. Considered and put aside by the owner for now.
- A mail company's software library. The one service used is called
  over plain HTTPS.
- More than the two providers. A third is one class when it is wanted.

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
the password encrypted by hand and is SMTP only. It also leaves the
link, the wording and the telling answer as they are.

**B. One provider, the owner's, called directly.** The least to build.
But the owner asked that another could be put in its place, and a single
implementation with no seam does not show that one can.

**C. A provider interface with two providers (chosen).** `IMailProvider`
sends one message. `SendGridMail` calls the service's web API over
HTTPS; `SmtpMail` talks to any mail server. A setting picks which. The
second provider is the proof of the seam, and is useful in itself: it is
what a developer or another owner with only a mailbox would use. The
web API is the better fit for shared hosting, where outgoing mail ports
are often closed.

Nothing outside the two provider classes and the place that picks one
names a provider.

## 5. Settings

In the production settings file, or the environment, beside the others.

| Setting | What it is |
|---|---|
| `Email:Provider` | `SendGrid` or `Smtp`. Mail is "set up" when this is given. |
| `Email:FromAddress` | The address messages come from. Required when mail is set up. |
| `Email:FromName` | The name shown beside it. "WellStrap" when not given. |
| `Email:SendGrid:ApiKey` | The service's API key. Required for `SendGrid`. |
| `Email:SendGrid:Endpoint` | The service's address. `https://api.sendgrid.com` when not given; the service has another for accounts held in the EU. |
| `Email:Smtp:Host` | The mail server's name. Required for `Smtp`. |
| `Email:Smtp:Port` | Its port. 587 when not given. |
| `Email:Smtp:Security` | `Auto` (default: the usual choice for the port), `StartTls`, `SslOnConnect`, or `None`. |
| `Email:Smtp:UserName` | What to sign in to the server as. May be empty. |
| `Email:Smtp:Password` | Its password. |

Stage 27's check gains refusals, each only when `Email:Provider` is
given: a provider that is not one of the two words; no `FromAddress`, or
one that is not an address; `SendGrid` with no API key, or an endpoint
that is not an https address; `Smtp` with no host, a user name with no
password, or a port or security word that cannot be read. A half-set
sender is a mistake worth stopping for. No `Email:Provider` at all is
not a problem and is not mentioned.

`Email:Smtp:Security = None` with a user name sends the password in the
clear. It is allowed, for a server on the same machine, and the Email
page says so in a warning line.

### 5.1 The seam

    public sealed record OutgoingMail(string To, string Subject, string Html, string Text);

    public interface IMailProvider
    {
        string Name { get; }                                   // the word in Email:Provider
        Task SendAsync(OutgoingMail mail, CancellationToken cancellationToken = default);
    }

A provider throws `MailNotSentException`, carrying a kind (key or
sign-in refused, from address refused, recipient refused, could not
reach it, took too long, other) and what the service or server
answered, word for word, with no key or password in it. Each provider
gives up after 20 seconds.

The from line is the site's, not the provider's: providers read it from
the common settings.

**The service's web API.** One HTTPS request to `/v3/mail/send` with the
key as a bearer token; plain and HTML bodies in one message; click and
open tracking turned off in the request, so the link arrives as written
and nothing reports whether the message was opened. Accepted means
status 202; any other status is a failure whose first error message is
what "the service said".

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

- **Set up:** what mail is sent through, in words; for the web API,
  "Set (not shown)" for the key; for a mail server, the server, port and
  security, the user name, and "Set (not shown)" or "None" for the
  password; the from line. A line saying these come from the settings
  file.
- **Send a test message to <my address>.** Sends one message to the
  signed-in administrator's own address and says either that the server
  took it, or "Not sent", what the server said word for word, and what
  that usually means for the usual faults: a key or sign-in refused, the
  from address refused, not being able to reach it.
- **No address on the administrator's own account:** the button is off
  and a line says to add one under Users.
- **Not set up:** a plain statement and where the settings are listed.

The page never shows or returns a key or a password. The test message goes
only to the caller's own address: it cannot be pointed at anyone else.

API: `GET /api/app/email` (what the page shows) and
`POST /api/app/email/send-test`.

## 8. When mail is not set up, and in development

With no `Email:Provider` the site sends nothing. It writes one line to
the log saying a message was not sent, with no part of the message.

On a developer's machine the provider is a third one, `Log`, named in
the development settings file: it sends nothing and writes the whole
message to the log, link included, so a developer can follow it. The
site refuses to start with `Log` outside development. (As first written
this section had the no-provider sender do the logging in development;
that left a developer with no form to ask from, so it became a provider
of its own.)

### 8.1 The same answer over the API

The framework offers "send me a reset link" over its HTTP API as well
as on the page, and there it refuses an unknown address in so many
words. The rule of section 6 is therefore kept in the account service
itself, which both the page and the API go through: an unknown address,
a known one, a failed send and a site with no mail all answer alike.

### 8.2 The same wait

The words being the same is not enough if the wait differs: an unknown
address answers at once, and a known one would answer only when its
message had gone, up to twenty seconds later. So the message is handed
to a small outbox and sent after the person has been answered. It is
still one try and then the log (section 2); nothing is kept across a
restart, and a message not yet sent when the site stops is lost.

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
- **The web API provider:** tests against a stand-in for the service
  (the HTTP request is caught inside the test): the request goes to the
  right address with the key as a bearer token, both bodies, the from
  line, and tracking off; 202 is success; 401, 403 and 400 come back as
  the right kind with the service's own words; a service that does not
  answer is given up on. The stand-in is written from the service's
  published documentation, not from the service.
- **The mail server provider:** tests against a small SMTP listener
  running inside the test: a message arrives as sent; a refused sign-in
  and a refused from address come back in the server's words; a closed
  port is told from a server that hangs.
- **The seam:** the setting picks the provider; everything above it is
  tested once, against a recording provider.
- **Settings:** each refusal, and silence when no provider is given.
- **The page:** React tests for each state in the mockup.
- **Not proved here:** anything against the real service. There is no
  account to test with and no way to reach it from where this is built.
  That proof is the owner pressing "Send a test message" on the hosted
  site with their own key, and the guides say so.

## 10. Guides

`production-settings.md` gains the settings table and the refusals.
`deploying-to-shared-hosting.md` gains a step (get a key from the mail
service and verify the from address with it, or make a mailbox; put the
details in the settings file; press the test button) and rows in "When
it goes wrong". The first-run guide says
where a developer finds the link in the log. The readiness review marks
gap 4.

## 11. Left to the builder

- The names of the classes, and how the framework's account emailer and
  forgot-password page model are replaced.
- The SMTP listener used in tests.
- The exact sentences for the usual faults.
- How the service's error answers are read into "what it said".

## 12. Open, for the owner

None. The key, and verifying the from address with the service, are the
owner's to do when setting the site up.

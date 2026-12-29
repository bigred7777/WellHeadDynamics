# WellStrap stage 37: sign-in protection

**Date:** 2026-12-26
**Status:** Picks approved by the owner on 2026-12-26. This document awaits approval.
**Mockups:** `docs/mockups/stage-37/`

## Why

The readiness review's row 15 says no limit on sign-in attempts or
request rates was found set, and that the framework's defaults were not
examined. The site is on the public internet with a sign-in page for
every tenant. Somebody guessing passwords should be slowed to nothing,
an honest person who mistypes should know what happened, and an
administrator should be able to see and end a lock.

## What is there today

Read from the code, not yet run:

- The sign-in page is the framework's, restyled. By the framework's
  defaults an account is locked for 5 minutes after 5 wrong passwords in
  a row. Nothing in the product sets, tests or documents that.
- A locked person is told the account is locked. Only a real account
  can lock, so that message tells a stranger the name exists.
- Every new account can be locked. (This document first said the Users
  dialog had a box for that. It did not: the dialog only passed the
  value through. The stage adds the box, as **Locks after wrong
  passwords**, ticked by default.)
- The Users list does not show that an account is locked, and nothing
  unlocks one.
- Nothing limits how fast one network address can try passwords.

## Goals

- 5 wrong passwords in a row lock an account for 5 minutes: set by the
  product, proved by tests, written in the guide.
- The Users list shows a locked account and until when; whoever may
  edit users can unlock it.
- The sign-in page never tells a stranger whether an account exists.
- One network address cannot try more than 20 sign-ins a minute.

## Not in this stage

- A second sign-in step (a code by mail or an app).
- Mail to anyone when an account locks.
- Limits on requests other than signing in and asking for a password
  reset link.
- A permanent lock, or a lock that grows with each repeat.
- A special case for the public demo account (see "The demo").

## Anti-goals

- An honest person locked out with no idea why or for how long.
- A limit by network address that locks out a whole office, or everyone
  at once because the host puts one address on every request.
- Anything that needs a new package, or a setting that must be right
  before the site will start.

## Approaches

**1. Rely on the framework's defaults and only document them.** Nothing
to build. But the numbers could change under us with a framework
update, nothing would tell an administrator an account is locked, and
the locked message keeps naming real accounts.

**2. Set the numbers ourselves, show and end locks in Users, and add a
per-address limit with what ships with .NET.** (Chosen.) The lock stays
the framework's own mechanism, which already works with the password
checks; the product pins the numbers, tests them, and adds the two
missing pieces around it. No new package.

**3. A captcha or an outside service in front of sign-in.** Stops
machines better than a rate limit does, but needs an account with a
third party, keys to keep, and a page that depends on someone else's
script. Too much for what the site is today; it can be added later
without undoing this stage.

## The account lock

- 5 wrong passwords in a row lock the account for 5 minutes. A right
  password before the fifth sets the count back to nothing.
- The two numbers are the framework's own settings, given the
  product's values in the product's code, so a framework update cannot
  move them. They are not put on a settings page in this stage.
- It applies to every account whose **Locks after wrong passwords** box
  is ticked, which is every new account. The box is added to the Users
  dialog in this stage.
- When the time passes the account opens by itself.
- Asking for a password reset link and using it works while locked, and
  setting a new password that way ends the lock.

## What the sign-in page says

One sentence for all of these: a wrong password, a name nobody has, and
a locked account.

> That user name and password did not sign you in. After 5 wrong tries
> an account is locked for 5 minutes.

The numbers in the sentence come from the settings, so the sentence
cannot disagree with what happens. The page keeps the user name typed
and clears the password, as now.

An account an administrator has made inactive is told the same sentence.

## Users: seeing and ending a lock

- In the Users list, beside "Active", a locked account shows **Locked
  until 9:47 AM**, by the organization's clock on a tenant and the
  server's on the host side. Past midnight it carries the day.
- The mark is worked out when the list is read; an account whose time
  has passed shows none.
- **Unlock** appears on that row for someone who may edit users. It ends
  the lock and sets the count of wrong tries back to nothing. It does
  not change the password or anything else. Pressing it on an account
  that is no longer locked does no harm.
- It works on the host side for host users and in a tenant for that
  tenant's users; a tenant's administrator can never reach another
  tenant's account.
- The framework's user list already carries when a lock ends. Unlocking
  is one new call of the product's own, held by the existing "edit
  users" permission. No new permission.

## The limit by network address

- At most 20 tries a minute from one address at signing in and at asking
  for a password reset link, counted together, whatever names are
  tried. Looking at the pages does not count; sending the forms does.
- Over the limit the page comes back with:

  > Too many sign-in tries from here. Wait a minute and try again.

  and the try is not looked at: it does not count against any account.
- One setting: `SignIn:TriesPerMinutePerAddress` (20 unless set; 0
  turns the limit off). A value that is not a
  number, or below 0, is treated as 20 and said so in the log once at
  start.
- It is built with the rate limiter that ships with .NET. Counts are
  kept in the site's memory: they are lost when the site restarts, and
  there is one site.
- **Whose address.** The limit is only as good as the address the site
  sees. Today the site trusts the forwarded scheme from the host's
  front end but not a forwarded address. Whether this host hands the
  visitor's own address to the site, or its own, cannot be seen from
  the code. So:
  - the site logs, once at start, that the limit is on and its number;
  - when a try is refused it logs the address it counted;
  - the hosting guide gets a short check: sign in wrongly a few times
    from two different connections and read the log. If both show the
    same address, set the limit to 0 until forwarding is sorted out,
    because otherwise every visitor shares one allowance;
  - trusting a forwarded address is not turned on blindly in this
    stage: a site that trusts it without a known front end lets anyone
    claim any address.

## The demo

The public demo's `admin` password is printed on the website. Anyone
can lock that account for 5 minutes by typing wrong passwords, and the
next visitor then cannot get in. This stage leaves that as it is and
says so in the hosting guide: the cure, if it becomes a nuisance, is to
untick **Locks after wrong passwords** on that one account in Users, which this
stage's Unlock button sits beside.

## Permissions and tenancy

- No new permission. Unlock needs "edit users" (`AbpIdentity.Users.Update`).
- A lock is on one account of one tenant, or of the host. The same user
  name in another tenant is another account and is not touched.

## Errors

- Unlock on an account that is not there (or is another tenant's): not
  found.
- Unlock without the permission: refused as any other.

## Testing

- 4 wrong passwords then the right one signs in; 5 wrong lock; the
  right password while locked does not sign in; after 5 minutes it
  does; a right password resets the count.
- The page's sentence is the same for a wrong password, an unknown
  name, a locked account and an inactive one, and carries the settings'
  numbers.
- The list shows the mark only while locked, by the tenant's clock;
  Unlock ends it and sets the count to nothing; another tenant's
  administrator gets not found; without the permission it is refused.
- The 21st try in a minute from one address gets the wait page and is
  not counted against the account; another address is unaffected; 0
  turns it off; a bad setting falls back to 20.
- Web tests for the mark, the button, and what shows without the
  permission.

## Left to the builder

- Whether the sentence is put in by a page model of the product's own
  or by replacing the framework's two messages, as long as the three
  cases cannot be told apart from the page or its status.
- The address and name of the unlock call.
- How the rate limiter is attached to the two form posts.

## Guides

- `first-run.md`: a step that locks an account, sees it in Users, and
  unlocks it.
- `deploying-to-shared-hosting.md`: the address check above, the
  setting, and the note about the demo account.
- `production-settings.md`: `SignIn:TriesPerMinutePerAddress`.
- `readiness-review.md`: row 15 closed, with what remains (the address
  the host shows is not yet known).

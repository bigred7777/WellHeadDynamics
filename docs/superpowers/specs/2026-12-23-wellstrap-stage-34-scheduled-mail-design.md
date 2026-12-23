# WellStrap stage 34: reports by mail on a schedule

## 1. Intent

The people who most need the Today page and the reports are often the
ones least likely to open a web site at six in the morning. This stage
lets each of them have WellStrap mail them: the Today page each morning,
and any report daily, weekly or monthly. Each message is that person's
own view, and nothing is sent that they did not ask for.

Mockups: `docs/mockups/stage-34/`.

## 2. Goals, non-goals, anti-goals

Goals
- **My mail**: a page where each tenant user schedules mail for
  themselves and sees what was sent.
- Two kinds: **Today**, and **a report** with its choices.
- A message is worked out as the person it goes to.
- It is sent by the site itself, and sent late, once, if the site was
  not running when it was due.
- A tenant's switch, and a list for whoever holds Setup.

Non-goals
- Mail to anyone who is not a user of the tenant.
- A workbook or any other attachment.
- Times off the hour, or a day of the month other than the 1st.
- Text messages.
- Mail the product decides to send on its own (alarms).

Anti-goals
- A message holding a well, a figure or a column its reader may not
  see on screen.
- The same message sent twice.
- A send that fails without a trace.
- Anything from a tenant reaching another tenant's user.

## 3. Approaches considered

A. **An outside scheduler calling an address on the site** with a
   secret. Reliable timing, but a secret to keep and an address that
   sends mail when called; and the shared host may not offer one.
B. **A worker inside the site** (chosen) that looks every five minutes
   for mail that is due, and catches up after the site has been
   stopped. Nothing to configure for it to work at all; to work on time
   on a host that stops idle sites, the site has to be kept awake,
   which the guide covers.
C. **The framework's background job queue**, one job per send. It adds
   a queue to reason about and still needs something to enqueue on
   time. The worker is less to go wrong.

## 4. What can be scheduled

A scheduled mail belongs to one user of one tenant and goes to that
user's address as it is when the mail is sent.

| | Today | A report |
|---|---|---|
| How often | Daily, on chosen weekdays (at least one) | Daily; weekly on a chosen day; monthly on the 1st |
| At | An hour, 12 AM to 11 PM, by the tenant's clock. Default 6 AM | The same |
| Covers | The Today page at that moment | See below |
| Choices | Skip a morning with nothing to show | The report's operator, lease, battery, route, foreman, superintendent, option, well or record |

What a report covers, by the kind of dates the report takes:

- A range: daily, yesterday alone; weekly, the seven days ending
  yesterday; monthly, last month.
- As of a date: the day it is sent.
- A month: the month yesterday was in; monthly, last month.
- No dates: as it is.

A report is added from **My mail → Add** with no narrowing (everything
the person may see), or from **Mail me this** on a report that has been
run, which carries that report's choices and not its dates. A report
that needs a well or a record can only be added from the report.

A person may have at most 20. Two of exactly the same thing at the same
time are refused.

## 5. What is sent

Every message is HTML with a plain-text twin, from the site's from
address (stage 29). Its foot says which organization it is from, that
the person scheduled it, and links to My mail. Links go to the tenant's
own address.

**Today.** Subject "Today at {organization}: {n} things across {m}
wells", or "…: nothing to show". The date and when it was worked out;
then each card the person has, as on the page: count, sentence, up to
five lines with the mark, "and N more"; a button to the page. Names are
text, not links.

**A report.** Subject "{report}, {dates} · {organization}". The
report's title, dates and choices in words; how many lines; then up to
50 lines as a table with group headings, and the totals of every line;
"and N more lines" past 50; a button that opens the report in WellStrap
already run. A report with no lines says "No lines." A wide report is
sent as it is; the button is the way to read it properly.

## 6. As the person

The message is worked out with the person as the current user: their
roles and permissions, and their wells, at the moment of sending. So:

- wells they may not see are not in it, and are not counted;
- a card they have no permission for is not in Today;
- a column that is empty for them on screen is empty in the mail;
- a report they may no longer run is **not sent**, saying so.

Not sent either, each with its reason on record: the user is no longer
active; the user has no address; the report no longer exists.

## 7. When it is sent

Each scheduled mail has **slots**: the moments it is due, on the
tenant's clock. Every five minutes the site, for each active tenant
whose switch is on, takes each scheduled mail and its latest slot at or
before now that has not been dealt with:

- due within the last **12 hours**: worked out and sent now. More than
  15 minutes late, the record says "Sent late";
- older than that: recorded as missed, not sent. Yesterday's Today is
  no use today;
- only the latest slot is ever sent: a site stopped for a week sends
  one message, not seven.

A slot is marked as dealt with **before** the message goes, so a crash
in between loses one message and never sends two. An hour that does not
exist on a day the clocks change is sent at the next hour; an hour that
happens twice is sent once.

A send that fails (the mail service refuses or does not answer) is
recorded and tried **once more**, an hour or more later, with the
message worked out afresh. The second failure is the end of it.

**Send now** on My mail sends that mail to its owner at once and records
it. It does not use up a slot.

The site must be running to send. On a host that stops idle sites, the
hosting guide says how to keep it awake: have something request the
site's health address every ten minutes. Without that, mail goes out
when the site next wakes, within the 12 hours, or is missed.

Nothing is sent, and My mail says why, when the site has no mail
provider, or the tenant has turned scheduled mail off. A slot that
passes while either is so is not recorded and not made up later.

## 8. The record

Every attempt is recorded: which scheduled mail, whose, the slot, when,
the outcome (sent, sent late, not sent, missed, skipped as empty) and a
short reason or summary ("25 things across 212 wells", "9 lines"). Never
the message, an address beyond the user's own, or what the mail service
said beyond its kind.

My mail shows the person's last 30 days. Records older than 90 days are
removed.

## 9. Who controls what

- Any user of a tenant may open My mail and schedule **Today**.
  Scheduling a report needs what running it needs.
- Setup → **Scheduled mail**, for whoever holds Setup: the tenant's
  switch (on by default), and everyone's scheduled mail by person, what,
  when and last outcome, with **Stop**. Not what any message said.
- Stopping removes the scheduled mail; its record stays.
- Removing a user removes their scheduled mail.
- The host side has no scheduled mail.

## 10. Data

Two tables, in each tenant's own database like the rest of its data: the
scheduled mails and the record of sends. One schema change.

## 11. Tests

- Slots: daily on weekdays, weekly, monthly; the tenant's zone; the two
  clock-change cases; the latest slot only; 12 hours and 15 minutes at
  their edges.
- Periods a report covers, for each kind of dates and each frequency.
- The runner, with the clock in the test's hands: sent on time; sent
  late; missed; never twice (run again, nothing); marked before
  sending; one retry and then no more; skipped when empty; switch off;
  no provider.
- As the person: a user on one route gets only that route in Today and
  in a report; a card or a report they may not see; job cost empty for
  someone without it; inactive user; no address.
- Tenants: one tenant's mail never goes to, or is listed for, another;
  a dedicated tenant's mail is kept in its own database and is sent.
- The messages: subject, both forms, 5 and 50 lines and "more", totals,
  links to the tenant's own address, nothing unescaped.
- My mail and Setup pages; "Mail me this"; the two nothing-is-sent
  states; limits (20, duplicates, at least one weekday).

## 12. Limits of this stage

- One running copy of the site is assumed. Two copies could each send
  the same slot; the hosting in use runs one.
- Timing depends on the site being awake. Whether the shared host
  offers a way to request an address on a schedule has not been
  confirmed; any outside service that requests an address will do.
- No message will have gone through the real mail service from here.

## 13. Left to the builder

Names of classes, tables and routes; how the person's identity is put
on for the duration of a send; the exact sentences and the look of the
messages within what the mockups show.

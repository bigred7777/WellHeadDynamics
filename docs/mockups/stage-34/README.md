# Stage 34 mockups: reports by mail on a schedule

Drawn before building. The design is
`docs/superpowers/specs/2026-12-23-wellstrap-stage-34-scheduled-mail-design.md`.
All names and figures are fictional.

| Screen | Mockup | Picture |
|---|---|---|
| My mail: what a person has scheduled, and what was sent | [my-mail.html](my-mail.html) | ![My mail](images/my-mail.png) |
| Scheduling a message, and "Mail me this" on a report | [schedule-dialog.html](schedule-dialog.html) | ![Scheduling](images/schedule-dialog.png) |
| Today, by mail | [mail-today.html](mail-today.html) | ![Today by mail](images/mail-today.png) |
| A report, by mail | [mail-report.html](mail-report.html) | ![A report by mail](images/mail-report.png) |
| Scheduled mail, under Setup | [setup-scheduled-mail.html](setup-scheduled-mail.html) | ![Scheduled mail under Setup](images/setup-scheduled-mail.png) |

What they are meant to settle:

- Each person schedules their own mail and can see what was sent.
- Two things can be mailed: the Today page, and any report.
- A message is worked out as the person it goes to, so it holds only
  what they may see.
- A report by mail is its head line, up to 50 lines, the totals and a
  button to the full report. No attachment in this stage.
- A tenant can turn scheduled mail off; whoever holds Setup can see and
  stop anyone's.

Where a built screen differs from its mockup, the built screen and its tests
are right and the mockup is history.

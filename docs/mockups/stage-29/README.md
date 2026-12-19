# Stage 29 mockups: email for forgotten passwords

Drawn before building. The design is
`docs/superpowers/specs/2026-12-18-wellstrap-stage-29-email-design.md`.
All names and addresses are fictional.

| Screen | Mockup | Picture |
|---|---|---|
| The sign-in page with and without the link, asking for a link, and following it | [forgot-password.html](forgot-password.html) | ![A forgotten password](images/forgot-password.png) |
| The message itself, its plain-text twin, and the test message | [email-message.html](email-message.html) | ![The password message](images/email-message.png) |
| The host side's Email page in each of its states | [host-email.html](host-email.html) | ![Email, on the host side](images/host-email.png) |

What they are meant to settle:

- With no mail server the "Forgot password?" link is not shown, and the
  page reached directly says so plainly.
- After asking, the page says the same thing whether or not the address
  has an account.
- The message is short, carries no pictures or tracking, names the
  user's own organization, and says the link lasts 2 hours.
- The host side can see whether mail is set up and through what (a mail
  service's web API, or a mail server), send itself a test, and is told
  what the service or server answered. A key or password is never shown.

Where a built screen differs from its mockup, the built screen and its tests
are right and the mockup is history.

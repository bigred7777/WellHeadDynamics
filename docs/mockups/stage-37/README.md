# Stage 37 mockups: sign-in protection

Drawn before building. The design is
`docs/superpowers/specs/2026-12-26-wellstrap-stage-37-sign-in-protection-design.md`.
All names are fictional.

| Screen | Mockup | Picture |
|---|---|---|
| Users, with a locked account and Unlock | [users-locked.html](users-locked.html) | ![Users: a locked account](images/users-locked.png) |
| What the sign-in page says when it refuses | [sign-in-refused.html](sign-in-refused.html) | ![Signing in: refused](images/sign-in-refused.png) |

What they are meant to settle:

- After 5 wrong passwords in a row an account is locked for 5 minutes.
  The Users list says until when, and whoever may edit users can unlock
  it at once.
- The sign-in page says the same sentence for a wrong password, a name
  nobody has, and a locked account, so it never tells a stranger which
  accounts exist.
- One network address trying more than 20 times in a minute is told to
  wait, whatever names it tries.

Where the built screen differs from a mockup, the built screen is right.

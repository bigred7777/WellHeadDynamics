# Stage 36 mockups: messages

Drawn before building. The design is
`docs/superpowers/specs/2026-12-25-wellstrap-stage-36-messages-design.md`.
All names and messages are fictional.

| Screen | Mockup | Picture |
|---|---|---|
| Messages, for a person in a tenant, and starting a conversation | [messages.html](messages.html) | ![Messages](images/messages.png) |
| Writing to support | [messages-support.html](messages-support.html) | ![Writing to support](images/messages-support.png) |
| The support inbox, on the host side | [support-inbox.html](support-inbox.html) | ![The support inbox](images/support-inbox.png) |

What they are meant to settle:

- A conversation is between two people of one tenant, or between one
  person and support. Only they can read it.
- Support is one shared inbox on the host side, for people who hold the
  Support role. An answer is shown to the tenant's person as from
  support, with a first name.
- Messages is reached from beside the person's name and carries a count
  of what is unread.
- Plain text. No groups, files, edits or deletions in this stage.

Where a built screen differs from its mockup, the built screen and its tests
are right and the mockup is history.

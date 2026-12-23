# Stage 32 mockups: failure pick lists and two failure reports

Drawn before building. The design is
`docs/superpowers/specs/2026-12-22-wellstrap-stage-32-failure-lists-design.md`.
All names and figures are fictional.

| Screen | Mockup | Picture |
|---|---|---|
| A well event, with "What failed" and "Cause" picked from lists | [event-failure.html](event-failure.html) | ![The failure on a well event](images/event-failure.png) |
| The two new lists under Setup | [setup-failure-lists.html](setup-failure-lists.html) | ![The failure lists under Setup](images/setup-failure-lists.png) |
| The Failures report | [report-failures.html](report-failures.html) | ![Failures](images/report-failures.png) |
| The Failure frequency by well report | [report-failure-frequency.html](report-failure-frequency.html) | ![Failure frequency by well](images/report-failure-frequency.png) |

What they are meant to settle:

- What failed and why are picked, not typed, so the same failure is
  counted as one thing. Both stay optional.
- The two lists are kept under Setup exactly as Event reasons is.
- Text typed before becomes list entries on upgrade; nothing is lost,
  and a tenant tidies by renaming.
- One report counts failures by what failed and cause, with wells, days
  down and job cost. The other ranks wells by how often they fail and
  marks the ones that failed again within 90 days.

Where a built screen differs from its mockup, the built screen and its tests
are right and the mockup is history.

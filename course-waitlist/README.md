# Course Waitlist — AI-Assisted Engineering Assessment

Enrollment, drop and FIFO waitlist promotion for **one course offering**, built as a small
.NET 8 service library with a CLI demo and xUnit tests. No starter project was supplied, so this
uses the brief's fallback: an in-memory service plus a command-line prototype.

| Deliverable | Location |
|---|---|
| Runnable code | `src/CourseWaitlist.Core` (service), `src/CourseWaitlist.Cli` (demo) |
| Automated tests | `tests/CourseWaitlist.Tests` (31 tests) |
| Design specification | [`docs/DESIGN.md`](docs/DESIGN.md) |
| AI prompt and use record | [`docs/AI_USAGE.md`](docs/AI_USAGE.md) |
| Limitations and follow-up risks | [`docs/LIMITATIONS.md`](docs/LIMITATIONS.md) |

## Key policies (summary)

- **Prerequisite rule:** a learner is eligible when they have completed *every* prerequisite course code of the offering (case-insensitive).
- **Ineligible at request time:** rejected with `PrerequisiteNotMet`. They are not enrolled and do **not** join the waitlist.
- **Ineligible when they reach the front of the queue:** **skipped and removed** from the waitlist, and the next learner in FIFO order is considered. Skipped ids are returned in `DropResult.SkippedLearnerIds` so a caller can notify them. A skipped learner who regains eligibility must enroll again and joins the back of the queue.
- **Duplicates:** a repeated enroll returns `AlreadyEnrolled` or `AlreadyWaitlisted` and creates no new record. A repeated drop returns `NotEnrolled` and changes nothing.

## Prerequisites

- .NET 8 SDK (`dotnet --version` should print `8.x`)

## Build and test

```bash
dotnet restore
dotnet build
dotnet test
```

Run a single test class:

```bash
dotnet test --filter "FullyQualifiedName~ConcurrencyTests"
```

## Run the CLI

```bash
dotnet run --project src/CourseWaitlist.Cli
```

Seeded offering: `CS201`, capacity 2, prerequisite `CS101`. Learners `alice`, `bob`, `carol` and `erin` have CS101; `dave` does not.

Commands: `enroll <id>`, `drop <id>`, `revoke <id> <course>` (demo helper that removes a completed course so you can see the skip policy), `status`, `help`, `exit`.

Scripted run (bash):

```bash
printf "enroll alice\nenroll bob\nenroll alice\nenroll dave\nenroll carol\nenroll erin\nenroll carol\nstatus\nrevoke carol CS101\ndrop alice\nstatus\ndrop alice\ndrop\nenroll ghost\nexit\n" \
  | dotnet run --project src/CourseWaitlist.Cli
```

Expected output:

```
[Enrolled] Learner 'alice' enrolled in CS201.
[Enrolled] Learner 'bob' enrolled in CS201.
[AlreadyEnrolled] Learner 'alice' is already enrolled.
[PrerequisiteNotMet] Learner 'dave' has not completed: CS101.
[Waitlisted] CS201 is full. Learner 'carol' is waitlisted at position 1.
[Waitlisted] CS201 is full. Learner 'erin' is waitlisted at position 2.
[AlreadyWaitlisted] Learner 'carol' is already on the waitlist at position 1.
Enrolled (2/2): alice, bob
Waitlist (FIFO): carol, erin
Removed CS101 from carol's completed courses.
[Dropped] Learner 'alice' dropped. Learner 'erin' promoted from the waitlist. Skipped and removed (no longer eligible): carol.
Enrolled (2/2): bob, erin
Waitlist (FIFO): (none)
[NotEnrolled] Learner 'alice' is not enrolled or waitlisted; nothing changed.
[InvalidRequest] Learner id is required.
[LearnerNotFound] Learner 'ghost' was not found.
```

## Project layout

```
CourseWaitlist.sln
src/
  CourseWaitlist.Core/
    Models.cs              Learner, CourseOffering (+ prerequisite check)
    Results.cs             EnrollResult / DropResult / OfferingSnapshot and status enums
    LearnerDirectory.cs    ILearnerDirectory + thread-safe in-memory implementation
    EnrollmentService.cs   Enroll / Drop / promotion, single lock, invariant checks
  CourseWaitlist.Cli/
    Program.cs             stdin-driven demo
tests/
  CourseWaitlist.Tests/
    EnrollmentTests.cs         capacity, full, duplicates, prerequisites, invalid input
    DropAndPromotionTests.cs   FIFO promotion, skip policy, repeated/invalid drops
    ConcurrencyTests.cs        parallel enroll/drop contention
    TestFixture.cs             shared setup
docs/
  DESIGN.md  AI_USAGE.md  LIMITATIONS.md
```

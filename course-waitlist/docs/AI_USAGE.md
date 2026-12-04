# AI Prompt and Use Record

> **Candor note.** An AI assistant did most of the first-draft engineering for this submission: design, code, tests and docs. This record says exactly what it produced, what was changed during verification, and how the work was checked. **Section 5 is the candidate's own review** and is written by the candidate, not the AI.

## 1. Tool

| Item | Value |
|---|---|
| Assistant | Claude (Anthropic), model Claude Opus 5.5, via claude.ai with a sandboxed Linux workspace (.NET 8 SDK) |
| Activities | Task decomposition, design, implementation, test design, mutation-style verification, documentation |
| Sensitive data | None. Prompts contained only the assessment brief; no credentials, employer code or personal data |

## 2. Prompts used

### Prompt 1: task handoff (candidate → AI)

The candidate attached the assessment PDF (`Course-Registration-AI-Assisted-Assessment.pdf`) together with the recruiter's email, which says, in summary: *complete the attached AI Engineering Assessment within 24 hours and share it as a GitHub link with all docs.*

No other instructions were given. The AI had to infer the language and stack. It chose **.NET 8 / C# / xUnit** because that is the candidate's primary stack.

### Prompt 2 onward

*(Add any follow-up prompts here, for example review questions you asked or changes you requested. See section 5.)*

## 3. What the AI produced (summary of responses)

| Area | AI output | Files |
|---|---|---|
| Decomposition | Split the brief into: domain model → result types → service with invariants → CLI → tests per acceptance criterion → docs | — |
| Policy decision | Proposed **skip-and-remove** for ineligible learners at the head of the queue; ineligible learners rejected at request time and never waitlisted | `EnrollmentService.cs`, `DESIGN.md §5` |
| Design | Result-enum API instead of exceptions; single lock per offering; explicit invariants I1–I3 checked after each mutation | `Results.cs`, `EnrollmentService.cs` |
| Implementation | `Learner`, `CourseOffering`, `ILearnerDirectory` + in-memory implementation, `EnrollmentService`, stdin CLI | `src/**` |
| Tests | 31 xUnit tests mapped to acceptance criterion 6 (see the table in section 4) | `tests/**` |
| Docs | README, design spec, limitations, this record | `README.md`, `docs/**` |

### Options the AI weighed and rejected (its own reasoning, recorded for transparency)

| Suggestion considered | Outcome | Reason |
|---|---|---|
| Retain ineligible learner at head and stop promotion | Rejected | Head-of-line blocking leaves a seat empty while eligible learners wait |
| Retain ineligible learner in place, skip over it | Rejected | Stale entries jump back in later; harder to reason about FIFO fairness |
| `SemaphoreSlim` / async API | Rejected | No I/O in the critical section; async adds noise without benefit |
| `ConcurrentQueue` / lock-free structures | Rejected | Enroll and promote are multi-step check-then-act operations; per-collection thread safety does not make them atomic |
| ASP.NET Core minimal API | Rejected | The brief allows service or CLI; an HTTP layer adds scope without exercising the core rules |
| Throwing exceptions for "course full" or "duplicate" | Rejected | These are expected outcomes, not errors |

## 4. Verification evidence

### 4.1 Test results

The workspace could not reach nuget.org (outbound access blocked), so `dotnet test` could not restore xUnit there. As an interim check, the AI compiled the **unmodified** test files with a minimal xUnit-compatible shim (`[Fact]`, `[Theory]`, `[InlineData]`, `Assert.*`) and a reflection runner. The shim is not part of the repository.

```
Passed: 31, Failed: 0      (run 3 times, all green)
```

**The candidate must re-run with real xUnit (`dotnet test`) and paste the output in section 5.**

### 4.2 Acceptance criteria → tests

| Criterion | Tests |
|---|---|
| AC1 enroll with capacity + prereq | `Enroll_WithCapacityAndPrereq_Enrolls` |
| AC2 full → waitlist once, no duplicates | `Enroll_WhenFull_EligibleLearnerIsWaitlistedInOrder`, `Enroll_Twice_DoesNotCreateDuplicateSeat`, `Enroll_TwiceWhileWaitlisted_JoinsWaitlistOnceAndKeepsPosition`, `Enroll_DuplicateIdDifferentCaseAndWhitespace_IsTreatedAsSameLearner`, `ParallelDuplicateEnrolls_CreateExactlyOneRecord` |
| AC3 drop → FIFO promotion | `Drop_PromotesEarliestWaitlistedLearner_Fifo`, `Drop_WithEmptyWaitlist_OpensSeat`, `MixedParallelDropsAndEnrolls_PreserveInvariants` |
| AC4 ineligible never enrolled/promoted, policy consistent | `Enroll_PrereqNotMet_WithSeatsOpen_IsRejected`, `Enroll_PrereqNotMet_WhenFull_DoesNotJoinWaitlist`, `Drop_SkipsAndRemovesWaitlistedLearnerWhoBecameIneligible`, `Drop_SkippedLearnerIsNotReconsideredOnLaterDrops`, `Drop_WhenEveryWaitlistedLearnerIsIneligible_SeatStaysOpenAndWaitlistEmpties`, `Drop_SkipsWaitlistedLearnerRemovedFromDirectory` |
| AC5 invalid / duplicate drops leave state intact | `Drop_Repeated_ReturnsNotEnrolledAndLeavesStateUnchanged`, `Drop_UnknownLearner_ReturnsNotEnrolled`, `Drop_InvalidId_ReturnsInvalidRequest` ×3, `Enroll_InvalidId_ReturnsInvalidRequest` ×3, `Enroll_UnknownLearner_ReturnsNotFoundWithoutStateChange`, `ParallelDuplicateDrops_DropOnceAndPromoteOnce` |
| AC6 concurrency | `ConcurrencyTests` (4 + 1 repeated-contention test) |

### 4.3 Mutation checks: do the tests catch real bugs?

The AI deliberately broke `EnrollmentService.cs` one way at a time, re-ran the suite, then restored the original file.

| Mutant | Result |
|---|---|
| Promote from the tail (LIFO) instead of the head | **Caught**: 6 tests failed |
| Ignore capacity on enroll | **Caught**: 6+ tests failed (I1 invariant) |
| Retain an ineligible learner at the back instead of removing | **Caught**: 4 tests failed (I3 invariant) |
| Remove the lock from `Enroll` | **Not caught initially** (0 failures) |

### 4.4 Correction made during verification (AI output edited)

The first version of `ConcurrencyTests` passed even with the lock removed: one burst of 200 parallel calls rarely reproduces the race. The AI **added** `RepeatedContentionForLastSeat_AlwaysHasExactlyOneWinner` (300 rounds × 16 contenders for 1 seat). With the lock removed, the suite then failed in **2 of 3 runs**; with the lock in place it passed in **3 of 3**. Race-based tests remain probabilistic; this is recorded in `LIMITATIONS.md`.

### 4.5 CLI smoke test

A scripted run of the CLI (see README) produced the expected statuses for: enroll, duplicate enroll, prerequisite failure, waitlisting, duplicate waitlist request, skip-and-remove on promotion, repeated drop, empty-id drop and unknown learner.

## 5. Candidate review *(to be completed by the candidate)*

| Artifact / decision | Accepted / Edited / Rejected | What I changed and why | How I verified |
|---|---|---|---|
| Skip-and-remove policy | | | |
| Result-enum API | | | |
| Single lock per offering | | | |
| Case-insensitive learner ids | | | |
| `EnrollmentService` implementation | | | |
| Test suite | | | |
| CLI | | | |
| Docs | | | |

**Local test run (`dotnet test`):**

```
(paste output here)
```

**Additional prompts I used, and outcomes:**

- …

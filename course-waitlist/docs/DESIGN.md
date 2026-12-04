# Design Specification: Course Waitlist Slice

## 1. Scope

One course offering: **enroll**, **drop**, and **FIFO waitlist promotion** with a prerequisite rule.
No starter project was supplied, so this follows the brief's fallback: an in-memory service and a CLI.
Out of scope by design: course catalog, multiple offerings or terms, persistence, identity, payments, UI and an HTTP API.

## 2. Service boundary

```
CLI / tests ──► EnrollmentService (one per offering) ──► ILearnerDirectory
                 │  Enroll(learnerId)  → EnrollResult
                 │  Drop(learnerId)    → DropResult
                 │  GetSnapshot()      → OfferingSnapshot (immutable copy)
```

- `EnrollmentService` owns all roster state (the enrolled list and the waitlist) for one `CourseOffering`.
- `ILearnerDirectory` is the only external dependency. It answers "who is this learner and what have they completed?" Learner data stays outside the service so eligibility can change independently, for example when a grade is revoked. That is what makes the promotion-time policy meaningful.
- Callers never get mutable state. `GetSnapshot()` returns copies.

## 3. Data and API design

| Type | Fields | Notes |
|---|---|---|
| `Learner` | `Id`, `CompletedCourses` | Id trimmed; course codes case-insensitive |
| `CourseOffering` | `OfferingId`, `CourseCode`, `Capacity` (≥ 1), `PrerequisiteCourseCodes` | Validated in constructor; exposes `MissingPrerequisites(learner)` |
| `EnrollResult` | `Status`, `Message`, `WaitlistPosition?` | `Succeeded` is true only when state changed |
| `DropResult` | `Status`, `Message`, `PromotedLearnerId?`, `SkippedLearnerIds` | Reports what the drop triggered |
| `OfferingSnapshot` | `Enrolled`, `Waitlist` (FIFO order), `Capacity`, `SeatsAvailable` | Read model |

**Result-based API, not exceptions.** Expected business outcomes such as a full course, a duplicate, a missing prerequisite or bad input are returned as status values. Exceptions are reserved for programming errors: invalid construction, or an invariant violation.

| `EnrollStatus` | When |
|---|---|
| `Enrolled` | Eligible, not already present, seat available |
| `Waitlisted` | Eligible, not already present, course full; includes 1-based position |
| `AlreadyEnrolled` / `AlreadyWaitlisted` | Duplicate request; no change |
| `PrerequisiteNotMet` | Missing at least one prerequisite; message lists them; no change |
| `LearnerNotFound` | Id not in the directory; no change |
| `InvalidRequest` | Null, empty or whitespace id; no change |

| `DropStatus` | When |
|---|---|
| `Dropped` | Learner held a seat; seat freed and promotion ran |
| `RemovedFromWaitlist` | Learner was waiting; removed, others keep their order |
| `NotEnrolled` | Not enrolled or waiting (covers unknown ids and repeated drops); no change |
| `InvalidRequest` | Null, empty or whitespace id; no change |

**Evaluation order in `Enroll`:** validate input → find learner → duplicate checks → prerequisite check → capacity.
Duplicate checks run *before* the prerequisite check so a repeated request always gets the same answer, even if eligibility changed in between.

**Identity:** learner ids are trimmed and compared with `OrdinalIgnoreCase`, so `"alice"` and `" ALICE "` are the same learner. The canonical id from the directory is what gets stored.

## 4. Invariants

Checked by `EnsureInvariants()` at the end of every mutating operation. It throws if one is violated, so bad state fails loudly instead of silently corrupting the roster.

| # | Invariant |
|---|---|
| I1 | `0 ≤ enrolled.Count ≤ Capacity` |
| I2 | A learner appears at most once across enrolled ∪ waitlist |
| I3 | If a seat is open, the waitlist is empty (promotion is immediate and complete) |

I3 is why `Enroll` only needs to check capacity. A newcomer can never take an open seat ahead of a waiting learner, because an open seat never coexists with a non-empty waitlist.

## 5. Prerequisite and waitlist rules

1. **Eligibility:** the learner has completed every course code in `PrerequisiteCourseCodes`. An offering with none means everyone is eligible.
2. **At request time:** an ineligible learner is rejected and does not join the waitlist, whether or not the course is full.
3. **Promotion:** when a drop frees a seat, the head of the waitlist is removed and **eligibility is re-checked**:
   - eligible → enrolled (promotion done);
   - no longer eligible, or no longer in the directory → **skipped and removed**; continue with the next head.
   The loop runs while a seat is open and learners remain. One drop frees one seat, so at most one learner is promoted per drop, but several may be skipped.
4. **Skipped learners** are reported in `DropResult.SkippedLearnerIds`. If they regain eligibility, they must enroll again and join the back of the queue.
5. **Eligibility is evaluated lazily**, only at request time and at the head of the queue. A learner deep in the queue who loses eligibility stays listed until they reach the head.

**Why skip-and-remove rather than retain?**

| Option | Problem |
|---|---|
| Retain at head and stop | Head-of-line blocking: one ineligible learner freezes the queue and leaves a seat empty while eligible learners wait (breaks I3) |
| Retain in place and skip over | The learner keeps "jumping" back in front once eligible again, and every promotion re-scans the same stale entries |
| **Skip and remove (chosen)** | Simple, deterministic, keeps I3. Cost: a learner who fixes eligibility quickly loses their place. Mitigated by reporting skipped ids so the caller can notify them |

## 6. Concurrency and persistence

- **Persistence:** in memory, per the brief. No database was added.
- **Concurrency:** one `lock` per `EnrollmentService` (that is, per offering) guards every read and write of the roster, including the directory lookup and the eligibility check used for the decision. Each operation is therefore atomic and linearizable: check-then-act races such as two callers taking the last seat, double enroll or double drop cannot happen.
- **Why a plain lock:** operations are short, CPU-only and synchronous. There is no I/O inside the critical section, so `SemaphoreSlim`/async locking or lock-free structures would add complexity without benefit. Contention only matters within one offering, which is the natural unit of consistency.
- **Mapping to a real database later:** the same boundary maps to one transaction per operation, with a row lock on the offering (`SELECT … FOR UPDATE` / `UPDLOCK`), unique constraints on `(offering_id, learner_id)` for enrollments and waitlist entries, and a monotonically increasing waitlist sequence column for FIFO order.

## 7. Key assumptions and tradeoffs

- One `EnrollmentService` instance per offering lives for the process lifetime; state is lost on restart.
- Lists with linear lookups are used because size is bounded by capacity plus waitlist length for one offering. A `HashSet` index would be the next step if waitlists grew into the thousands.
- `EnsureInvariants()` is O(n) and runs on every mutation. That is a deliberate safety-over-speed choice at this scale.
- The waitlist has no length limit and no expiry.
- Promotion is automatic: there is no "offer a seat, learner must accept within N hours" flow.
- Messages are for humans. Callers should branch on `Status`, not on message text.

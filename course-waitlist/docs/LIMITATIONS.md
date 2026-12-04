# Limitations and Follow-up Risks

Things found within the scope of this slice that a production version would need to address.

## Limitations

1. **In-memory only.** All enrollment and waitlist state is lost on restart. Multiple processes or servers would each hold their own conflicting copy.
2. **Single-process concurrency.** The `lock` serialises callers within one process only. Running more than one instance needs a database transaction with a row lock, or another distributed coordination mechanism (see DESIGN.md §6).
3. **Lazy eligibility.** A waitlisted learner who loses eligibility is only removed when they reach the head of the queue. Until then they count toward the visible waitlist length and see a position they can never use.
4. **No seat-offer window.** Promotion is immediate and automatic. A real system often offers the seat and waits for acceptance; that would change I3 and the promotion loop.
5. **Skipped learners lose their place.** This is the documented policy, but it is a product decision that a registrar may want to revisit (for example, a grace period for grade corrections).
6. **No notifications or audit trail.** `DropResult` reports promoted and skipped learners, but nothing persists or sends these events.
7. **Capacity is fixed at construction.** Reducing capacity below the current enrolled count, or increasing it and promoting from the waitlist, is not supported.
8. **Linear lookups.** Fine for one offering's roster. Very large waitlists would need an index.

## Risks

- **Concurrency tests are probabilistic.** They show the lock is necessary: with the lock removed, the suite failed in 2 of 3 runs during verification. A passing run is strong evidence but not proof. The real guarantee comes from the single-lock design, which is simple enough to check by reading.
- **Directory consistency.** Eligibility is read from `ILearnerDirectory` inside the lock, but the directory is not part of the same transaction. A grade change made at the same instant as a promotion may or may not be seen. With a real database both reads should be in one transaction.
- **Identifier normalisation.** Ids are trimmed and compared case-insensitively. If an upstream system treats `A1` and `a1` as different learners, this would merge them.
- **Error message stability.** Message text is not a contract. Clients must use the status enums.

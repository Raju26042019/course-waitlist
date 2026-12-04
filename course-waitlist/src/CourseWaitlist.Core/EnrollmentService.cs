namespace CourseWaitlist.Core;

/// <summary>
/// Enrollment, drop and FIFO waitlist promotion for ONE course offering.
///
/// Policies (see docs/DESIGN.md):
///  - Eligibility = learner has completed every prerequisite course code.
///  - An ineligible learner is never enrolled and never joins the waitlist.
///  - Eligibility is re-checked at promotion time. A waitlisted learner who is no
///    longer eligible (or no longer exists) is SKIPPED AND REMOVED from the waitlist;
///    the next learner in FIFO order is considered. Skipped ids are returned to the caller.
///
/// Concurrency: every read and write of roster state happens under one lock, so each
/// operation is atomic and the invariants below hold between operations.
/// Invariants:
///  I1  0 &lt;= enrolled count &lt;= capacity
///  I2  a learner appears at most once across enrolled + waitlist
///  I3  if a seat is open, the waitlist is empty (promotion is immediate)
/// </summary>
public sealed class EnrollmentService
{
    private static readonly StringComparer IdComparer = StringComparer.OrdinalIgnoreCase;

    private readonly object _gate = new();
    private readonly CourseOffering _offering;
    private readonly ILearnerDirectory _learners;

    // Order of enrollment is kept for readable snapshots; size is bounded by capacity.
    private readonly List<string> _enrolled = new();
    // FIFO: index 0 is the head of the queue.
    private readonly List<string> _waitlist = new();

    public EnrollmentService(CourseOffering offering, ILearnerDirectory learners)
    {
        _offering = offering ?? throw new ArgumentNullException(nameof(offering));
        _learners = learners ?? throw new ArgumentNullException(nameof(learners));
    }

    public CourseOffering Offering => _offering;

    public EnrollResult Enroll(string? learnerId)
    {
        if (string.IsNullOrWhiteSpace(learnerId))
            return new EnrollResult(EnrollStatus.InvalidRequest, "Learner id is required.");

        lock (_gate)
        {
            var learner = _learners.Find(learnerId);
            if (learner is null)
                return new EnrollResult(EnrollStatus.LearnerNotFound, $"Learner '{learnerId.Trim()}' was not found.");

            // Duplicate checks come before eligibility so a repeated request always gets
            // the same answer and never creates a second record.
            if (Contains(_enrolled, learner.Id))
                return new EnrollResult(EnrollStatus.AlreadyEnrolled, $"Learner '{learner.Id}' is already enrolled.");

            var position = IndexOf(_waitlist, learner.Id);
            if (position >= 0)
                return new EnrollResult(EnrollStatus.AlreadyWaitlisted,
                    $"Learner '{learner.Id}' is already on the waitlist at position {position + 1}.", position + 1);

            var missing = _offering.MissingPrerequisites(learner);
            if (missing.Count > 0)
                return new EnrollResult(EnrollStatus.PrerequisiteNotMet,
                    $"Learner '{learner.Id}' has not completed: {string.Join(", ", missing)}.");

            EnrollResult result;
            if (_enrolled.Count < _offering.Capacity)
            {
                _enrolled.Add(learner.Id);
                result = new EnrollResult(EnrollStatus.Enrolled, $"Learner '{learner.Id}' enrolled in {_offering.CourseCode}.");
            }
            else
            {
                _waitlist.Add(learner.Id);
                result = new EnrollResult(EnrollStatus.Waitlisted,
                    $"{_offering.CourseCode} is full. Learner '{learner.Id}' is waitlisted at position {_waitlist.Count}.",
                    _waitlist.Count);
            }

            EnsureInvariants();
            return result;
        }
    }

    public DropResult Drop(string? learnerId)
    {
        if (string.IsNullOrWhiteSpace(learnerId))
            return new DropResult(DropStatus.InvalidRequest, "Learner id is required.", null, Array.Empty<string>());

        var id = learnerId.Trim();

        lock (_gate)
        {
            var seatIndex = IndexOf(_enrolled, id);
            if (seatIndex >= 0)
            {
                var droppedId = _enrolled[seatIndex];
                _enrolled.RemoveAt(seatIndex);

                var (promoted, skipped) = PromoteWhileSeatsOpen();
                EnsureInvariants();

                var message = promoted is null
                    ? $"Learner '{droppedId}' dropped. No eligible learner was waiting; seat remains open."
                    : $"Learner '{droppedId}' dropped. Learner '{promoted}' promoted from the waitlist.";
                if (skipped.Count > 0)
                    message += $" Skipped and removed (no longer eligible): {string.Join(", ", skipped)}.";

                return new DropResult(DropStatus.Dropped, message, promoted, skipped);
            }

            var queueIndex = IndexOf(_waitlist, id);
            if (queueIndex >= 0)
            {
                var removedId = _waitlist[queueIndex];
                _waitlist.RemoveAt(queueIndex);
                EnsureInvariants();
                return new DropResult(DropStatus.RemovedFromWaitlist,
                    $"Learner '{removedId}' removed from the waitlist.", null, Array.Empty<string>());
            }

            // Covers unknown learners and repeated drops: no state change.
            return new DropResult(DropStatus.NotEnrolled,
                $"Learner '{id}' is not enrolled or waitlisted; nothing changed.", null, Array.Empty<string>());
        }
    }

    public OfferingSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            return new OfferingSnapshot(_offering.OfferingId, _offering.Capacity, _enrolled.ToArray(), _waitlist.ToArray());
        }
    }

    // Caller must hold _gate.
    private (string? Promoted, IReadOnlyList<string> Skipped) PromoteWhileSeatsOpen()
    {
        string? promoted = null;
        var skipped = new List<string>();

        while (_enrolled.Count < _offering.Capacity && _waitlist.Count > 0)
        {
            var candidateId = _waitlist[0];
            _waitlist.RemoveAt(0);

            var candidate = _learners.Find(candidateId);
            if (candidate is null || _offering.MissingPrerequisites(candidate).Count > 0)
            {
                skipped.Add(candidateId); // policy: skip and remove
                continue;
            }

            _enrolled.Add(candidateId);
            promoted = candidateId; // one drop opens one seat, so at most one promotion
        }

        return (promoted, skipped);
    }

    // Caller must hold _gate. Cheap at this size; fails loudly rather than corrupting state silently.
    private void EnsureInvariants()
    {
        if (_enrolled.Count > _offering.Capacity)
            throw new InvalidOperationException("Invariant I1 violated: enrolled count exceeds capacity.");

        var all = _enrolled.Concat(_waitlist).ToList();
        if (all.Count != all.Distinct(IdComparer).Count())
            throw new InvalidOperationException("Invariant I2 violated: duplicate learner record.");

        if (_enrolled.Count < _offering.Capacity && _waitlist.Count > 0)
            throw new InvalidOperationException("Invariant I3 violated: open seat while learners are waiting.");
    }

    private static bool Contains(List<string> ids, string id) => IndexOf(ids, id) >= 0;

    private static int IndexOf(List<string> ids, string id) => ids.FindIndex(x => IdComparer.Equals(x, id));
}

namespace CourseWaitlist.Core;

public enum EnrollStatus
{
    Enrolled,
    Waitlisted,
    AlreadyEnrolled,
    AlreadyWaitlisted,
    PrerequisiteNotMet,
    LearnerNotFound,
    InvalidRequest
}

public sealed record EnrollResult(EnrollStatus Status, string Message, int? WaitlistPosition = null)
{
    /// <summary>True only when this call changed state (new seat or new waitlist entry).</summary>
    public bool Succeeded => Status is EnrollStatus.Enrolled or EnrollStatus.Waitlisted;
}

public enum DropStatus
{
    Dropped,
    RemovedFromWaitlist,
    NotEnrolled,
    InvalidRequest
}

public sealed record DropResult(
    DropStatus Status,
    string Message,
    string? PromotedLearnerId,
    IReadOnlyList<string> SkippedLearnerIds)
{
    public bool Succeeded => Status is DropStatus.Dropped or DropStatus.RemovedFromWaitlist;
}

/// <summary>Point-in-time, immutable copy of the offering's roster.</summary>
public sealed record OfferingSnapshot(
    string OfferingId,
    int Capacity,
    IReadOnlyList<string> Enrolled,
    IReadOnlyList<string> Waitlist)
{
    public int SeatsAvailable => Capacity - Enrolled.Count;
}

using CourseWaitlist.Core;

namespace CourseWaitlist.Tests;

/// <summary>Builds a service with a CS101 prerequisite and a configurable capacity.</summary>
internal sealed class TestFixture
{
    public const string Prereq = "CS101";

    public TestFixture(int capacity, params string[] eligibleLearners)
    {
        Directory = new InMemoryLearnerDirectory(eligibleLearners.Select(id => new Learner(id, new[] { Prereq })));
        Offering = new CourseOffering("CS201-01", "CS201", capacity, new[] { Prereq });
        Service = new EnrollmentService(Offering, Directory);
    }

    public InMemoryLearnerDirectory Directory { get; }
    public CourseOffering Offering { get; }
    public EnrollmentService Service { get; }

    public void AddIneligible(string id) => Directory.Upsert(new Learner(id));

    /// <summary>Simulates a prerequisite grade being revoked while the learner waits.</summary>
    public void RevokePrereq(string id) => Directory.Upsert(new Learner(id));

    public OfferingSnapshot Snapshot => Service.GetSnapshot();
}

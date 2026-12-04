using CourseWaitlist.Core;
using Xunit;

namespace CourseWaitlist.Tests;

public class EnrollmentTests
{
    [Fact]
    public void Enroll_WithCapacityAndPrereq_Enrolls()
    {
        var f = new TestFixture(2, "alice");

        var result = f.Service.Enroll("alice");

        Assert.Equal(EnrollStatus.Enrolled, result.Status);
        Assert.True(result.Succeeded);
        Assert.Equal(new[] { "alice" }, f.Snapshot.Enrolled);
        Assert.Equal(1, f.Snapshot.SeatsAvailable);
        Assert.Empty(f.Snapshot.Waitlist);
    }

    [Fact]
    public void Enroll_WhenFull_EligibleLearnerIsWaitlistedInOrder()
    {
        var f = new TestFixture(1, "alice", "bob", "carol");
        f.Service.Enroll("alice");

        var bob = f.Service.Enroll("bob");
        var carol = f.Service.Enroll("carol");

        Assert.Equal(EnrollStatus.Waitlisted, bob.Status);
        Assert.Equal(1, bob.WaitlistPosition);
        Assert.Equal(EnrollStatus.Waitlisted, carol.Status);
        Assert.Equal(2, carol.WaitlistPosition);
        Assert.Equal(new[] { "alice" }, f.Snapshot.Enrolled);
        Assert.Equal(new[] { "bob", "carol" }, f.Snapshot.Waitlist);
    }

    [Fact]
    public void Enroll_Twice_DoesNotCreateDuplicateSeat()
    {
        var f = new TestFixture(3, "alice");
        f.Service.Enroll("alice");

        var again = f.Service.Enroll("alice");

        Assert.Equal(EnrollStatus.AlreadyEnrolled, again.Status);
        Assert.False(again.Succeeded);
        Assert.Single(f.Snapshot.Enrolled);
    }

    [Fact]
    public void Enroll_DuplicateIdDifferentCaseAndWhitespace_IsTreatedAsSameLearner()
    {
        var f = new TestFixture(3, "alice");
        f.Service.Enroll("alice");

        var again = f.Service.Enroll("  ALICE ");

        Assert.Equal(EnrollStatus.AlreadyEnrolled, again.Status);
        Assert.Single(f.Snapshot.Enrolled);
    }

    [Fact]
    public void Enroll_TwiceWhileWaitlisted_JoinsWaitlistOnceAndKeepsPosition()
    {
        var f = new TestFixture(1, "alice", "bob", "carol");
        f.Service.Enroll("alice");
        f.Service.Enroll("bob");
        f.Service.Enroll("carol");

        var again = f.Service.Enroll("bob");

        Assert.Equal(EnrollStatus.AlreadyWaitlisted, again.Status);
        Assert.Equal(1, again.WaitlistPosition);
        Assert.Equal(new[] { "bob", "carol" }, f.Snapshot.Waitlist);
    }

    [Fact]
    public void Enroll_PrereqNotMet_WithSeatsOpen_IsRejected()
    {
        var f = new TestFixture(2);
        f.AddIneligible("dave");

        var result = f.Service.Enroll("dave");

        Assert.Equal(EnrollStatus.PrerequisiteNotMet, result.Status);
        Assert.Contains("CS101", result.Message);
        Assert.Empty(f.Snapshot.Enrolled);
        Assert.Empty(f.Snapshot.Waitlist);
    }

    [Fact]
    public void Enroll_PrereqNotMet_WhenFull_DoesNotJoinWaitlist()
    {
        var f = new TestFixture(1, "alice");
        f.AddIneligible("dave");
        f.Service.Enroll("alice");

        var result = f.Service.Enroll("dave");

        Assert.Equal(EnrollStatus.PrerequisiteNotMet, result.Status);
        Assert.Empty(f.Snapshot.Waitlist);
    }

    [Fact]
    public void Enroll_UnknownLearner_ReturnsNotFoundWithoutStateChange()
    {
        var f = new TestFixture(2, "alice");

        var result = f.Service.Enroll("ghost");

        Assert.Equal(EnrollStatus.LearnerNotFound, result.Status);
        Assert.Empty(f.Snapshot.Enrolled);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Enroll_InvalidId_ReturnsInvalidRequest(string? id)
    {
        var f = new TestFixture(2, "alice");

        var result = f.Service.Enroll(id);

        Assert.Equal(EnrollStatus.InvalidRequest, result.Status);
        Assert.Empty(f.Snapshot.Enrolled);
        Assert.Empty(f.Snapshot.Waitlist);
    }

    [Fact]
    public void Offering_WithZeroCapacity_IsRejectedAtConstruction()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CourseOffering("X-01", "X", 0));
    }
}

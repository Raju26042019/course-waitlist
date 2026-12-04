using CourseWaitlist.Core;
using Xunit;

namespace CourseWaitlist.Tests;

public class DropAndPromotionTests
{
    [Fact]
    public void Drop_WithEmptyWaitlist_OpensSeat()
    {
        var f = new TestFixture(2, "alice");
        f.Service.Enroll("alice");

        var result = f.Service.Drop("alice");

        Assert.Equal(DropStatus.Dropped, result.Status);
        Assert.Null(result.PromotedLearnerId);
        Assert.Empty(f.Snapshot.Enrolled);
        Assert.Equal(2, f.Snapshot.SeatsAvailable);
    }

    [Fact]
    public void Drop_PromotesEarliestWaitlistedLearner_Fifo()
    {
        var f = new TestFixture(2, "alice", "bob", "carol", "dave", "erin");
        foreach (var id in new[] { "alice", "bob", "carol", "dave", "erin" })
            f.Service.Enroll(id);

        var first = f.Service.Drop("alice");
        var second = f.Service.Drop("bob");

        Assert.Equal("carol", first.PromotedLearnerId);
        Assert.Equal("dave", second.PromotedLearnerId);
        Assert.Equal(new[] { "carol", "dave" }, f.Snapshot.Enrolled);
        Assert.Equal(new[] { "erin" }, f.Snapshot.Waitlist);
    }

    [Fact]
    public void Drop_SkipsAndRemovesWaitlistedLearnerWhoBecameIneligible()
    {
        var f = new TestFixture(1, "alice", "bob", "carol");
        f.Service.Enroll("alice");
        f.Service.Enroll("bob");
        f.Service.Enroll("carol");
        f.RevokePrereq("bob"); // bob is at the head of the queue but no longer eligible

        var result = f.Service.Drop("alice");

        Assert.Equal("carol", result.PromotedLearnerId);
        Assert.Equal(new[] { "bob" }, result.SkippedLearnerIds);
        Assert.Equal(new[] { "carol" }, f.Snapshot.Enrolled);
        Assert.Empty(f.Snapshot.Waitlist); // bob was removed, not retained
    }

    [Fact]
    public void Drop_SkippedLearnerIsNotReconsideredOnLaterDrops()
    {
        var f = new TestFixture(1, "alice", "bob", "carol", "dave");
        foreach (var id in new[] { "alice", "bob", "carol", "dave" })
            f.Service.Enroll(id);
        f.RevokePrereq("bob");
        f.Service.Drop("alice");                                  // skips bob, promotes carol
        f.Directory.Upsert(new Learner("bob", new[] { "CS101" })); // bob regains eligibility

        var result = f.Service.Drop("carol");

        Assert.Equal("dave", result.PromotedLearnerId);           // bob does not jump back in
        Assert.Empty(result.SkippedLearnerIds);
    }

    [Fact]
    public void Drop_WhenEveryWaitlistedLearnerIsIneligible_SeatStaysOpenAndWaitlistEmpties()
    {
        var f = new TestFixture(1, "alice", "bob", "carol");
        f.Service.Enroll("alice");
        f.Service.Enroll("bob");
        f.Service.Enroll("carol");
        f.RevokePrereq("bob");
        f.RevokePrereq("carol");

        var result = f.Service.Drop("alice");

        Assert.Null(result.PromotedLearnerId);
        Assert.Equal(new[] { "bob", "carol" }, result.SkippedLearnerIds);
        Assert.Equal(1, f.Snapshot.SeatsAvailable);
        Assert.Empty(f.Snapshot.Waitlist);
    }

    [Fact]
    public void Drop_SkipsWaitlistedLearnerRemovedFromDirectory()
    {
        var f = new TestFixture(1, "alice", "bob", "carol");
        f.Service.Enroll("alice");
        f.Service.Enroll("bob");
        f.Service.Enroll("carol");
        f.Directory.Remove("bob");

        var result = f.Service.Drop("alice");

        Assert.Equal("carol", result.PromotedLearnerId);
        Assert.Equal(new[] { "bob" }, result.SkippedLearnerIds);
    }

    [Fact]
    public void Drop_Repeated_ReturnsNotEnrolledAndLeavesStateUnchanged()
    {
        var f = new TestFixture(1, "alice", "bob", "carol");
        f.Service.Enroll("alice");
        f.Service.Enroll("bob");
        f.Service.Enroll("carol");
        f.Service.Drop("alice"); // promotes bob
        var before = f.Snapshot;

        var again = f.Service.Drop("alice");

        Assert.Equal(DropStatus.NotEnrolled, again.Status);
        Assert.False(again.Succeeded);
        Assert.Null(again.PromotedLearnerId);
        Assert.Equal(before.Enrolled, f.Snapshot.Enrolled);
        Assert.Equal(before.Waitlist, f.Snapshot.Waitlist);
    }

    [Fact]
    public void Drop_UnknownLearner_ReturnsNotEnrolled()
    {
        var f = new TestFixture(1, "alice");
        f.Service.Enroll("alice");

        var result = f.Service.Drop("ghost");

        Assert.Equal(DropStatus.NotEnrolled, result.Status);
        Assert.Equal(new[] { "alice" }, f.Snapshot.Enrolled);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Drop_InvalidId_ReturnsInvalidRequest(string? id)
    {
        var f = new TestFixture(1, "alice", "bob");
        f.Service.Enroll("alice");
        f.Service.Enroll("bob");

        var result = f.Service.Drop(id);

        Assert.Equal(DropStatus.InvalidRequest, result.Status);
        Assert.Equal(new[] { "alice" }, f.Snapshot.Enrolled);
        Assert.Equal(new[] { "bob" }, f.Snapshot.Waitlist);
    }

    [Fact]
    public void Drop_WaitlistedLearner_RemovesThemAndKeepsOthersInOrder()
    {
        var f = new TestFixture(1, "alice", "bob", "carol", "dave");
        foreach (var id in new[] { "alice", "bob", "carol", "dave" })
            f.Service.Enroll(id);

        var result = f.Service.Drop("carol");

        Assert.Equal(DropStatus.RemovedFromWaitlist, result.Status);
        Assert.Equal(new[] { "alice" }, f.Snapshot.Enrolled);
        Assert.Equal(new[] { "bob", "dave" }, f.Snapshot.Waitlist);
    }

    [Fact]
    public void PromotedLearner_EnrollingAgain_GetsAlreadyEnrolled()
    {
        var f = new TestFixture(1, "alice", "bob");
        f.Service.Enroll("alice");
        f.Service.Enroll("bob");
        f.Service.Drop("alice");

        var result = f.Service.Enroll("bob");

        Assert.Equal(EnrollStatus.AlreadyEnrolled, result.Status);
        Assert.Equal(new[] { "bob" }, f.Snapshot.Enrolled);
    }

    [Fact]
    public void DroppedLearner_CanReEnroll_AtBackOfQueue()
    {
        var f = new TestFixture(1, "alice", "bob", "carol");
        f.Service.Enroll("alice");
        f.Service.Enroll("bob");
        f.Service.Enroll("carol");
        f.Service.Drop("alice"); // bob promoted, carol waiting

        var result = f.Service.Enroll("alice");

        Assert.Equal(EnrollStatus.Waitlisted, result.Status);
        Assert.Equal(new[] { "carol", "alice" }, f.Snapshot.Waitlist);
    }
}

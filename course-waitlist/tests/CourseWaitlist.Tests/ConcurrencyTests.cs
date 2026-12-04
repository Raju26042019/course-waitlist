using CourseWaitlist.Core;
using Xunit;

namespace CourseWaitlist.Tests;

/// <summary>
/// Hammers the single lock with parallel callers released together by a gate,
/// then checks capacity, uniqueness and FIFO-position invariants.
/// </summary>
public class ConcurrencyTests
{
    private static async Task<T[]> RunTogether<T>(int count, Func<int, T> action)
    {
        using var gate = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, count)
            .Select(i => Task.Run(() => { gate.Wait(); return action(i); }))
            .ToArray();
        gate.Set();
        return await Task.WhenAll(tasks);
    }

    [Fact]
    public async Task ParallelEnrolls_NeverExceedCapacity_AndAssignUniqueWaitlistPositions()
    {
        const int capacity = 10, learners = 200;
        var ids = Enumerable.Range(0, learners).Select(i => $"L{i:000}").ToArray();
        var f = new TestFixture(capacity, ids);

        var results = await RunTogether(learners, i => f.Service.Enroll(ids[i]));

        Assert.Equal(capacity, results.Count(r => r.Status == EnrollStatus.Enrolled));
        Assert.Equal(learners - capacity, results.Count(r => r.Status == EnrollStatus.Waitlisted));

        var positions = results.Where(r => r.WaitlistPosition.HasValue).Select(r => r.WaitlistPosition!.Value).OrderBy(p => p);
        Assert.Equal(Enumerable.Range(1, learners - capacity), positions);

        var s = f.Snapshot;
        Assert.Equal(capacity, s.Enrolled.Count);
        Assert.Equal(learners, s.Enrolled.Concat(s.Waitlist).Distinct().Count());
    }

    [Fact]
    public async Task RepeatedContentionForLastSeat_AlwaysHasExactlyOneWinner()
    {
        // A single round rarely exposes a race; many short rounds make a missing lock fail reliably.
        const int rounds = 300, contenders = 16;
        var ids = Enumerable.Range(0, contenders).Select(i => $"C{i:00}").ToArray();

        for (var round = 0; round < rounds; round++)
        {
            var f = new TestFixture(1, ids);

            var results = await RunTogether(contenders, i => f.Service.Enroll(ids[i]));

            Assert.Equal(1, results.Count(r => r.Status == EnrollStatus.Enrolled));
            Assert.Equal(1, f.Snapshot.Enrolled.Count);
            Assert.Equal(contenders - 1, f.Snapshot.Waitlist.Count);
        }
    }

    [Fact]
    public async Task ParallelDuplicateEnrolls_CreateExactlyOneRecord()
    {
        var f = new TestFixture(5, "alice");

        var results = await RunTogether(50, _ => f.Service.Enroll("alice"));

        Assert.Equal(1, results.Count(r => r.Status == EnrollStatus.Enrolled));
        Assert.Equal(49, results.Count(r => r.Status == EnrollStatus.AlreadyEnrolled));
        Assert.Single(f.Snapshot.Enrolled);
    }

    [Fact]
    public async Task ParallelDuplicateDrops_DropOnceAndPromoteOnce()
    {
        var f = new TestFixture(1, "alice", "bob", "carol");
        f.Service.Enroll("alice");
        f.Service.Enroll("bob");
        f.Service.Enroll("carol");

        var results = await RunTogether(50, _ => f.Service.Drop("alice"));

        Assert.Equal(1, results.Count(r => r.Status == DropStatus.Dropped));
        Assert.Equal(49, results.Count(r => r.Status == DropStatus.NotEnrolled));
        Assert.Equal(new[] { "bob" }, f.Snapshot.Enrolled);
        Assert.Equal(new[] { "carol" }, f.Snapshot.Waitlist);
    }

    [Fact]
    public async Task MixedParallelDropsAndEnrolls_PreserveInvariants()
    {
        const int capacity = 5;
        var initial = Enumerable.Range(0, 20).Select(i => $"A{i:00}").ToArray();
        var late = Enumerable.Range(0, 20).Select(i => $"B{i:00}").ToArray();
        var f = new TestFixture(capacity, initial.Concat(late).ToArray());
        foreach (var id in initial) f.Service.Enroll(id);
        var firstSeated = f.Snapshot.Enrolled.ToArray();

        await RunTogether(late.Length + firstSeated.Length, i =>
            i < late.Length ? (object)f.Service.Enroll(late[i]) : f.Service.Drop(firstSeated[i - late.Length]));

        var s = f.Snapshot;
        Assert.Equal(capacity, s.Enrolled.Count);                       // waitlist was never empty, so seats refill
        Assert.DoesNotContain(s.Enrolled, id => firstSeated.Contains(id));
        Assert.Equal(s.Enrolled.Count + s.Waitlist.Count, s.Enrolled.Concat(s.Waitlist).Distinct().Count());
        Assert.Equal(initial.Length + late.Length - firstSeated.Length, s.Enrolled.Count + s.Waitlist.Count);
        // The original A-queue was ahead of every B, so the 5 promotions must be A05..A09 in FIFO order.
        Assert.Equal(initial.Skip(capacity).Take(capacity), s.Enrolled);
    }
}

using System.Collections.Concurrent;

namespace CourseWaitlist.Core;

/// <summary>Source of learner records and their completed courses.</summary>
public interface ILearnerDirectory
{
    Learner? Find(string learnerId);
}

/// <summary>Thread-safe in-memory directory used by the CLI and the tests.</summary>
public sealed class InMemoryLearnerDirectory : ILearnerDirectory
{
    private readonly ConcurrentDictionary<string, Learner> _learners = new(StringComparer.OrdinalIgnoreCase);

    public InMemoryLearnerDirectory(IEnumerable<Learner>? learners = null)
    {
        foreach (var learner in learners ?? Enumerable.Empty<Learner>())
            Upsert(learner);
    }

    public Learner? Find(string learnerId) =>
        string.IsNullOrWhiteSpace(learnerId) ? null
        : _learners.TryGetValue(learnerId.Trim(), out var learner) ? learner : null;

    /// <summary>Adds or replaces a learner (e.g. a prerequisite grade is revoked).</summary>
    public void Upsert(Learner learner)
    {
        ArgumentNullException.ThrowIfNull(learner);
        _learners[learner.Id] = learner;
    }

    public bool Remove(string learnerId) => _learners.TryRemove(learnerId.Trim(), out _);
}

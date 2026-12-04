namespace CourseWaitlist.Core;

/// <summary>A learner and the course codes they have completed.</summary>
public sealed class Learner
{
    public Learner(string id, IEnumerable<string>? completedCourses = null)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Learner id is required.", nameof(id));

        Id = id.Trim();
        CompletedCourses = new HashSet<string>(
            (completedCourses ?? Enumerable.Empty<string>()).Select(c => c.Trim()),
            StringComparer.OrdinalIgnoreCase);
    }

    public string Id { get; }
    public IReadOnlySet<string> CompletedCourses { get; }
}

/// <summary>The single course offering this slice manages.</summary>
public sealed class CourseOffering
{
    public CourseOffering(string offeringId, string courseCode, int capacity, IEnumerable<string>? prerequisiteCourseCodes = null)
    {
        if (string.IsNullOrWhiteSpace(offeringId))
            throw new ArgumentException("Offering id is required.", nameof(offeringId));
        if (string.IsNullOrWhiteSpace(courseCode))
            throw new ArgumentException("Course code is required.", nameof(courseCode));
        if (capacity < 1)
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity must be at least 1.");

        OfferingId = offeringId.Trim();
        CourseCode = courseCode.Trim();
        Capacity = capacity;
        PrerequisiteCourseCodes = new HashSet<string>(
            (prerequisiteCourseCodes ?? Enumerable.Empty<string>()).Select(c => c.Trim()),
            StringComparer.OrdinalIgnoreCase);
    }

    public string OfferingId { get; }
    public string CourseCode { get; }
    public int Capacity { get; }
    public IReadOnlySet<string> PrerequisiteCourseCodes { get; }

    /// <summary>Prerequisites the learner has not completed (empty when eligible).</summary>
    public IReadOnlyList<string> MissingPrerequisites(Learner learner) =>
        PrerequisiteCourseCodes
            .Where(code => !learner.CompletedCourses.Contains(code))
            .OrderBy(code => code, StringComparer.OrdinalIgnoreCase)
            .ToList();
}

using CourseWaitlist.Core;

// Minimal CLI over the service. Reads commands from stdin, so it works interactively
// or with piped input:  printf "enroll alice\nstatus\n" | dotnet run --project src/CourseWaitlist.Cli

var directory = new InMemoryLearnerDirectory(new[]
{
    new Learner("alice", new[] { "CS101" }),
    new Learner("bob",   new[] { "CS101" }),
    new Learner("carol", new[] { "CS101" }),
    new Learner("dave"),                      // missing CS101
    new Learner("erin",  new[] { "CS101" }),
});

var offering = new CourseOffering("CS201-2027S-01", "CS201", capacity: 2, prerequisiteCourseCodes: new[] { "CS101" });
var service = new EnrollmentService(offering, directory);

Console.WriteLine($"Offering {offering.OfferingId} ({offering.CourseCode}), capacity {offering.Capacity}, prerequisite: CS101");
Console.WriteLine("Seeded learners: alice, bob, carol, erin (have CS101), dave (does not). Type 'help' for commands.");

string? line;
while ((line = Console.ReadLine()) is not null)
{
    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (parts.Length == 0) continue;

    var command = parts[0].ToLowerInvariant();
    var arg = parts.Length > 1 ? parts[1] : null;

    switch (command)
    {
        case "enroll":
            var enroll = service.Enroll(arg);
            Console.WriteLine($"[{enroll.Status}] {enroll.Message}");
            break;

        case "drop":
            var drop = service.Drop(arg);
            Console.WriteLine($"[{drop.Status}] {drop.Message}");
            break;

        case "revoke":
            // Demo helper: remove a completed course so the skip policy can be seen.
            if (arg is null || parts.Length < 3) { Console.WriteLine("usage: revoke <learnerId> <courseCode>"); break; }
            var existing = directory.Find(arg);
            if (existing is null) { Console.WriteLine($"Learner '{arg}' was not found."); break; }
            directory.Upsert(new Learner(existing.Id,
                existing.CompletedCourses.Where(c => !c.Equals(parts[2], StringComparison.OrdinalIgnoreCase))));
            Console.WriteLine($"Removed {parts[2]} from {existing.Id}'s completed courses.");
            break;

        case "status":
            var s = service.GetSnapshot();
            Console.WriteLine($"Enrolled ({s.Enrolled.Count}/{s.Capacity}): {Format(s.Enrolled)}");
            Console.WriteLine($"Waitlist (FIFO): {Format(s.Waitlist)}");
            break;

        case "help":
            Console.WriteLine("enroll <id> | drop <id> | revoke <id> <course> | status | exit");
            break;

        case "exit":
        case "quit":
            return;

        default:
            Console.WriteLine($"Unknown command '{command}'. Type 'help'.");
            break;
    }
}

static string Format(IReadOnlyList<string> ids) => ids.Count == 0 ? "(none)" : string.Join(", ", ids);

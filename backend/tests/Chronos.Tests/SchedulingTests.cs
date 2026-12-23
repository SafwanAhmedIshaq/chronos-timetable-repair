using Chronos.Domain;
using Chronos.Infrastructure.Security;
using Chronos.Scheduling;
using Xunit;

namespace Chronos.Tests;

/// <summary>A small department: 3 days x 3 periods, 3 rooms (one lab), 3 sections, 4 faculty.</summary>
internal static class Fixtures
{
    public static ScheduleProblem SmallProblem()
    {
        var slots = new List<SlotInfo>();
        var id = 1;
        for (var d = 0; d < 3; d++)
            for (var p = 1; p <= 3; p++)
                slots.Add(new SlotInfo(id++, d, p));
        var rooms = new List<RoomInfo> { new(1, "R-1", 50, RoomType.Lecture), new(2, "R-2", 40, RoomType.Lecture), new(3, "LAB", 45, RoomType.Lab) };
        var sessions = new List<SessionRequest>();
        var offering = 1;
        foreach (var (section, students) in new[] { (1, 45), (2, 38), (3, 30) })
        {
            sessions.Add(new(offering, 0, section, section, students, RoomType.Lecture, $"C{offering} S{section} #1"));
            sessions.Add(new(offering, 1, section, section, students, RoomType.Lecture, $"C{offering} S{section} #2"));
            offering++;
            sessions.Add(new(offering, 0, 4, section, students, RoomType.Lab, $"L{offering} S{section} #1"));
            offering++;
        }
        return new ScheduleProblem
        {
            Slots = slots,
            Rooms = rooms,
            Sessions = sessions,
            FacultyMaxPerDay = new() { [1] = 2, [2] = 2, [3] = 2, [4] = 2 }
        };
    }

    public static ScheduleResult Solve(ScheduleProblem p, bool mpp = false) =>
        new CpSatSchedulingEngine().Solve(p, new SolveOptions { MinimisePerturbation = mpp, TimeLimitSeconds = 10 });
}

public class ValidatorTests
{
    [Fact]
    public void Detects_room_faculty_and_section_clashes()
    {
        var p = Fixtures.SmallProblem();
        var a = new Dictionary<string, Placement>
        {
            ["1:0"] = new(1, 1),
            ["1:1"] = new(1, 1), // same offering, same slot and room: room, faculty and section clash
        };
        var types = ScheduleValidator.Validate(p, a).Select(c => c.Type).ToHashSet();
        Assert.Contains(ConflictType.RoomClash, types);
        Assert.Contains(ConflictType.FacultyClash, types);
        Assert.Contains(ConflictType.SectionClash, types);
        Assert.Contains(ConflictType.Unassigned, types); // the other sessions are missing
    }

    [Fact]
    public void Detects_capacity_room_type_and_unavailability()
    {
        var p = Fixtures.SmallProblem();
        p.FacultyUnavailable.Add((1, 5));
        var a = new Dictionary<string, Placement> { ["1:0"] = new(5, 2), ["2:0"] = new(6, 1) };
        var types = ScheduleValidator.Validate(p, a).Select(c => c.Type).ToHashSet();
        Assert.Contains(ConflictType.RoomCapacity, types);     // 45 students in a 40-seat room
        Assert.Contains(ConflictType.FacultyUnavailable, types);
        Assert.Contains(ConflictType.RoomType, types);         // lab session in a lecture room
    }

    [Fact]
    public void Completed_sessions_are_not_invalidated_by_later_disruptions()
    {
        var p = Fixtures.SmallProblem();
        p.RoomUnavailable.Add((1, 1));
        p.Fixed["1:0"] = new FixedPlacement(1, 1, Completed: true);
        var conflicts = ScheduleValidator.Validate(p, new Dictionary<string, Placement> { ["1:0"] = new(1, 1) });
        Assert.DoesNotContain(conflicts, c => c.Type == ConflictType.RoomUnavailable);
    }
}

public class CpSatTests
{
    [Fact]
    public void Generates_a_timetable_with_no_hard_conflicts()
    {
        var p = Fixtures.SmallProblem();
        var r = Fixtures.Solve(p);
        Assert.True(r.IsUsable, string.Join(" ", r.Messages));
        Assert.Equal(p.Sessions.Count, r.Assignment.Count);
        Assert.Equal(0, ScheduleValidator.HardCount(ScheduleValidator.Validate(p, r.Assignment)));
    }

    [Fact]
    public void Spreads_sessions_of_one_course_over_different_days()
    {
        var p = Fixtures.SmallProblem();
        var r = Fixtures.Solve(p);
        Assert.Equal(0, QualityEvaluator.Evaluate(p, r.Assignment).SameDayRepeats);
    }

    [Fact]
    public void Reports_infeasibility_instead_of_returning_a_schedule()
    {
        var p = Fixtures.SmallProblem();
        foreach (var s in p.Slots) p.RoomUnavailable.Add((3, s.Id)); // the only lab is closed all week
        var r = Fixtures.Solve(p);
        Assert.Equal(SolveStatus.Infeasible, r.Status);
        Assert.Empty(r.Assignment);
        Assert.NotEmpty(r.Messages);
    }

    [Fact]
    public void Minimal_perturbation_repair_moves_only_affected_sessions()
    {
        var p = Fixtures.SmallProblem();
        var original = Fixtures.Solve(p).Assignment;

        // Disruption: faculty 1 becomes unavailable wherever their first session was.
        var repair = Fixtures.SmallProblem();
        foreach (var kv in original) repair.Baseline[kv.Key] = kv.Value;
        repair.FacultyUnavailable.Add((1, original["1:0"].SlotId));

        var mpp = Fixtures.Solve(repair, mpp: true);
        var full = Fixtures.Solve(repair, mpp: false);
        Assert.True(mpp.IsUsable);
        Assert.Equal(0, ScheduleValidator.HardCount(ScheduleValidator.Validate(repair, mpp.Assignment)));

        var mppChanges = ChangeAnalyzer.Compare(repair.Sessions, original, mpp.Assignment);
        var fullChanges = ChangeAnalyzer.Compare(repair.Sessions, original, full.Assignment);
        Assert.Contains(mppChanges.Changes, c => c.SessionKey == "1:0");
        Assert.True(mppChanges.SessionsMoved <= fullChanges.SessionsMoved);
        Assert.True(mppChanges.SessionsMoved <= 2, $"Expected a small repair, moved {mppChanges.SessionsMoved}.");
    }

    [Fact]
    public void Locked_sessions_never_move()
    {
        var p = Fixtures.SmallProblem();
        p.Fixed["1:0"] = new FixedPlacement(9, 1, Completed: false);
        var r = Fixtures.Solve(p);
        Assert.Equal(new Placement(9, 1), r.Assignment["1:0"]);
    }
}

public class GreedyTests
{
    [Fact]
    public void Greedy_keeps_valid_sessions_and_moves_broken_ones()
    {
        var p = Fixtures.SmallProblem();
        var original = Fixtures.Solve(p).Assignment;
        var repair = Fixtures.SmallProblem();
        foreach (var kv in original) repair.Baseline[kv.Key] = kv.Value;
        repair.RoomUnavailable.Add((original["1:0"].RoomId, original["1:0"].SlotId));

        var r = new GreedyRepairEngine().Solve(repair, new SolveOptions());
        Assert.True(r.IsUsable, string.Join(" ", r.Messages));
        Assert.Equal(0, ScheduleValidator.HardCount(ScheduleValidator.Validate(repair, r.Assignment)));
        var changes = ChangeAnalyzer.Compare(repair.Sessions, original, r.Assignment);
        Assert.Equal(1, changes.SessionsMoved);
    }
}

public class SecurityTests
{
    [Fact]
    public void Password_hash_verifies_only_the_right_password()
    {
        var hash = PasswordHasher.Hash("Chronos@123");
        Assert.True(PasswordHasher.Verify("Chronos@123", hash));
        Assert.False(PasswordHasher.Verify("wrong", hash));
        Assert.NotEqual(hash, PasswordHasher.Hash("Chronos@123")); // salted
    }
}

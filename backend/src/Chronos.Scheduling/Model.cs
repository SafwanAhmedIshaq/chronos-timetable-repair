using Chronos.Domain;

namespace Chronos.Scheduling;

public sealed record SlotInfo(int Id, int Day, int Period);

public sealed record RoomInfo(int Id, string Code, int Capacity, RoomType Type);

/// <summary>One exam paper (course + section) that needs a sitting and a room. <see cref="Key"/> is "offeringId:index".</summary>
public sealed record SessionRequest(
    int OfferingId,
    int SessionIndex,
    int FacultyId,
    int SectionId,
    int StudentCount,
    RoomType RoomType,
    string Label)
{
    public string Key => MakeKey(OfferingId, SessionIndex);
    public static string MakeKey(int offeringId, int sessionIndex) => $"{offeringId}:{sessionIndex}";
}

public sealed record Placement(int SlotId, int RoomId);

/// <summary>A placement the solver must keep. Completed sessions already took place, so disruptions no longer apply to them.</summary>
public sealed record FixedPlacement(int SlotId, int RoomId, bool Completed)
{
    public Placement ToPlacement() => new(SlotId, RoomId);
}

/// <summary>Weights for the soft constraints and for disruption in repair mode. All integers so CP-SAT can use them.</summary>
public sealed class ScheduleWeights
{
    /// <summary>Penalty per session whose time slot differs from the baseline (repair only).</summary>
    public int TimeChange { get; set; } = 10;
    /// <summary>Penalty per session whose room differs from the baseline (repair only).</summary>
    public int RoomChange { get; set; } = 4;
    /// <summary>Penalty per extra exam a section sits on the same day.</summary>
    public int SameDayRepeat { get; set; } = 20;
    /// <summary>Penalty per exam above an invigilator's daily limit.</summary>
    public int FacultyOverload { get; set; } = 5;
    /// <summary>Penalty per exam placed in the last sitting of a day.</summary>
    public int LatePeriod { get; set; } = 1;
    /// <summary>Multiplier for faculty slot preferences (avoid = penalty, prefer = bonus).</summary>
    public int Preference { get; set; } = 1;
}

/// <summary>
/// Everything a scheduler needs, independent of the database. Built by the application layer
/// from EF entities, consumed by every engine and by the validator.
/// </summary>
public sealed class ScheduleProblem
{
    public List<SlotInfo> Slots { get; init; } = [];
    public List<RoomInfo> Rooms { get; init; } = [];
    public List<SessionRequest> Sessions { get; init; } = [];
    public HashSet<(int FacultyId, int SlotId)> FacultyUnavailable { get; init; } = [];
    public HashSet<(int RoomId, int SlotId)> RoomUnavailable { get; init; } = [];
    public Dictionary<(int FacultyId, int SlotId), int> FacultyPreferences { get; init; } = [];
    public Dictionary<int, int> FacultyMaxPerDay { get; init; } = [];
    /// <summary>Locked or completed sessions, keyed by session key.</summary>
    public Dictionary<string, FixedPlacement> Fixed { get; init; } = [];
    /// <summary>The current schedule, for repair. Empty when generating from scratch.</summary>
    public Dictionary<string, Placement> Baseline { get; init; } = [];
    public ScheduleWeights Weights { get; init; } = new();

    public IEnumerable<int> Days => Slots.Select(s => s.Day).Distinct().OrderBy(d => d);
    public int LastPeriodOf(int day) => Slots.Where(s => s.Day == day).Select(s => s.Period).DefaultIfEmpty(0).Max();
}

public enum SolveStatus
{
    Optimal,
    Feasible,
    Infeasible,
    Timeout,
    Invalid
}

public sealed class SolveOptions
{
    /// <summary>When true and the problem has a baseline, changes from the baseline are penalised.</summary>
    public bool MinimisePerturbation { get; init; }
    public double TimeLimitSeconds { get; init; } = 15;
    public int Workers { get; init; } = Math.Clamp(Environment.ProcessorCount, 1, 8);
}

public sealed class ScheduleResult
{
    public SolveStatus Status { get; init; }
    public Dictionary<string, Placement> Assignment { get; init; } = [];
    public long ElapsedMilliseconds { get; set; }
    public List<string> Messages { get; init; } = [];
    public string Engine { get; init; } = string.Empty;
    public bool IsUsable => Status is SolveStatus.Optimal or SolveStatus.Feasible;
}

/// <summary>Port for the optimisation engine, so the solver can be swapped or benchmarked.</summary>
public interface ISchedulingEngine
{
    string Name { get; }
    ScheduleResult Solve(ScheduleProblem problem, SolveOptions options);
}

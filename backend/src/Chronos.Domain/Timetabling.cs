namespace Chronos.Domain;

public enum TimetableStatus
{
    Draft = 0,
    Published = 1,
    Archived = 2,
    Rejected = 3
}

/// <summary>
/// One version of the weekly timetable. Versions form a chain through <see cref="ParentId"/>,
/// which is what makes history and rollback possible. Only one version is Published at a time.
/// </summary>
public class Timetable
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int VersionNumber { get; set; }
    public int? ParentId { get; set; }
    public TimetableStatus Status { get; set; } = TimetableStatus.Draft;
    /// <summary>How this version came to exist: Generated, Repair:MinimalPerturbation, Rollback, Manual …</summary>
    public string Origin { get; set; } = "Generated";
    /// <summary>Optional teaching week the version applies from (repairs for selected weeks).</summary>
    public int? EffectiveFromWeek { get; set; }
    public string? Notes { get; set; }
    public double QualityPenalty { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime? PublishedAt { get; set; }
    public string? PublishedBy { get; set; }
    public List<ScheduledSession> Sessions { get; set; } = [];
}

/// <summary>A single meeting of a course offering placed in a slot and a room.</summary>
public class ScheduledSession
{
    public int Id { get; set; }
    public int TimetableId { get; set; }
    public int OfferingId { get; set; }
    public CourseOffering? Offering { get; set; }
    /// <summary>0-based index of this meeting within the offering's weekly sessions.</summary>
    public int SessionIndex { get; set; }
    public int TimeSlotId { get; set; }
    public TimeSlot? TimeSlot { get; set; }
    public int RoomId { get; set; }
    public Room? Room { get; set; }
    /// <summary>Locked sessions are never moved by the solver.</summary>
    public bool IsLocked { get; set; }
    /// <summary>Completed sessions already took place this week and are kept as they are.</summary>
    public bool IsCompleted { get; set; }
}

public enum DisruptionType
{
    FacultyAbsence = 0,
    RoomClosure = 1,
    SlotBlocked = 2
}

/// <summary>
/// An event that may make the published timetable infeasible. A null Day means the whole week;
/// a null TimeSlotId means every slot of the given day(s).
/// </summary>
public class Disruption
{
    public int Id { get; set; }
    public DisruptionType Type { get; set; }
    public int? FacultyId { get; set; }
    public Faculty? Faculty { get; set; }
    public int? RoomId { get; set; }
    public Room? Room { get; set; }
    public int? Day { get; set; }
    public int? TimeSlotId { get; set; }
    public TimeSlot? TimeSlot { get; set; }
    public int? Week { get; set; }
    /// <summary>Calendar date of the disruption (must be today or later, inside the exam week).</summary>
    public DateOnly? Date { get; set; }
    public string Reason { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
}

public enum RepairStrategy
{
    MinimalPerturbation = 0,
    Greedy = 1,
    FullRegeneration = 2
}

public enum ProposalStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Failed = 3
}

/// <summary>One candidate repair. Its schedule lives in a Draft timetable version.</summary>
public class RepairProposal
{
    public int Id { get; set; }
    /// <summary>Proposals made in the same "find repairs" request share a batch id so they can be compared.</summary>
    public Guid BatchId { get; set; }
    public int BaseTimetableId { get; set; }
    public int? ProposedTimetableId { get; set; }
    public RepairStrategy Strategy { get; set; }
    public ProposalStatus Status { get; set; } = ProposalStatus.Pending;
    public bool Feasible { get; set; }
    public string SolverStatus { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public int TimeChanges { get; set; }
    public int RoomChanges { get; set; }
    public int SessionsMoved { get; set; }
    public double QualityPenalty { get; set; }
    public double BaseQualityPenalty { get; set; }
    public int RemainingConflicts { get; set; }
    public long SolveMilliseconds { get; set; }
    public int? Week { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime? DecidedAt { get; set; }
    public string? DecidedBy { get; set; }
}

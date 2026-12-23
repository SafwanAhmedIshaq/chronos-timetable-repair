using System.ComponentModel.DataAnnotations;
using Chronos.Domain;
using Chronos.Scheduling;

namespace Chronos.Api.Contracts;

public record LoginRequest([Required] string Username, [Required] string Password);

public record LoginResponse(string Token, DateTime Expires, UserDto User);

public record UserDto(int Id, string Username, string DisplayName, string Role, int? FacultyId, int? SectionId)
{
    public static UserDto From(User u) => new(u.Id, u.Username, u.DisplayName, u.Role, u.FacultyId, u.SectionId);
}

public record CreateUserRequest(
    [Required, StringLength(50, MinimumLength = 3)] string Username,
    [Required] string DisplayName,
    [Required, MinLength(8)] string Password,
    [Required] string Role,
    int? FacultyId,
    int? SectionId);

public record SessionDto(
    int Id, int OfferingId, int SessionIndex,
    string CourseCode, string CourseTitle, RoomType RoomType,
    int SectionId, string SectionCode,
    int FacultyId, string FacultyName,
    int SlotId, int Day, int Period,
    int RoomId, string RoomCode,
    bool IsLocked, bool IsCompleted)
{
    public static SessionDto From(ScheduledSession s) => new(
        s.Id, s.OfferingId, s.SessionIndex,
        s.Offering!.Course!.Code, s.Offering.Course.Title, s.Offering.Course.RequiredRoomType,
        s.Offering.SectionId, s.Offering.Section!.Code,
        s.Offering.FacultyId, s.Offering.Faculty!.Name,
        s.TimeSlotId, s.TimeSlot!.Day, s.TimeSlot.Period,
        s.RoomId, s.Room!.Code,
        s.IsLocked, s.IsCompleted);
}

public record TimetableSummaryDto(
    int Id, string Name, int VersionNumber, int? ParentId, TimetableStatus Status, string Origin,
    int? EffectiveFromWeek, string? Notes, double QualityPenalty,
    DateTime CreatedAt, string CreatedBy, DateTime? PublishedAt, string? PublishedBy)
{
    public static TimetableSummaryDto From(Timetable t) => new(
        t.Id, t.Name, t.VersionNumber, t.ParentId, t.Status, t.Origin, t.EffectiveFromWeek, t.Notes,
        t.QualityPenalty, t.CreatedAt, t.CreatedBy, t.PublishedAt, t.PublishedBy);
}

public record TimetableDto(TimetableSummaryDto Summary, IReadOnlyList<SessionDto> Sessions, IReadOnlyList<ConflictDto> Conflicts, QualityBreakdown? Quality);

public record ConflictDto(string Type, string Severity, string Message, IReadOnlyList<string> SessionKeys)
{
    public static ConflictDto From(Conflict c) => new(c.Type.ToString(), c.Severity.ToString(), c.Message, c.SessionKeys);
}

public record GenerateRequest(string? Name, [Range(1, 300)] double? TimeLimitSeconds);

public record GenerateResponse(bool Success, string Status, IReadOnlyList<string> Messages, long SolveMilliseconds, TimetableSummaryDto? Timetable);

public record CloneRequest(string? Name);

public record MoveSessionRequest([Required] int SlotId, [Required] int RoomId, bool DryRun = false);

public record SessionFlagsRequest(bool? IsLocked, bool? IsCompleted);

public record PublishResponse(bool Published, TimetableSummaryDto Timetable, IReadOnlyList<ConflictDto> Conflicts);

public record DisruptionRequest(
    [Required] DisruptionType Type,
    int? FacultyId,
    int? RoomId,
    [Range(0, 6)] int? Day,
    int? TimeSlotId,
    [Range(1, 20)] int? Week,
    [Required, StringLength(300, MinimumLength = 3)] string Reason,
    DateOnly? Date = null);

public record DisruptionDto(
    int Id, DisruptionType Type, int? FacultyId, string? FacultyName, int? RoomId, string? RoomCode,
    int? Day, int? TimeSlotId, string? SlotLabel, int? Week, string Reason, bool IsActive,
    DateTime CreatedAt, string CreatedBy, int AffectedSessions, DateOnly? Date = null)
{
    public string Scope => TimeSlotId is not null ? (Date is DateOnly sd ? $"{sd:ddd d MMM}, " : "") + (SlotLabel ?? "One sitting")
        : Day is int d ? (Date is DateOnly dd ? $"All of {dd:dddd d MMM yyyy}" : $"All of {TimeSlot.DayNames[d]}") : "Whole exam week";
}

public record ExamCalendarDto(DateOnly WeekStart, DateOnly WeekEnd, DateOnly Today, IReadOnlyList<DateOnly> Days);

public record FindRepairsRequest(int? Week, [Range(1, 120)] double? TimeLimitSeconds, List<RepairStrategy>? Strategies);

public record ChangeDto(string SessionKey, string Label, int? FromSlotId, string? FromSlot, string? FromRoom, int? ToSlotId, string? ToSlot, string? ToRoom, bool TimeChanged, bool RoomChanged);

public record ProposalDetailDto(RepairProposal Proposal, IReadOnlyList<ChangeDto> Changes);

public record AvailabilityRequest(List<int> UnavailableSlotIds, List<PreferenceItem> Preferences);

public record PreferenceItem(int SlotId, [Range(-5, 5)] int Weight);

public record BenchmarkRequest([Range(1, 50)] int Scenarios = 10, int Seed = 42, [Range(1, 60)] double TimeLimitSeconds = 5);

using Chronos.Domain;
using Chronos.Infrastructure.Data;
using Chronos.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace Chronos.Infrastructure.Services;

public sealed record GenerateResult(bool Success, string Status, IReadOnlyList<string> Messages, long SolveMilliseconds, Timetable? Timetable);

public sealed record PublishResult(bool Published, Timetable Timetable, IReadOnlyList<Conflict> Conflicts);

/// <summary>Timetable versions: generation, validation, manual edits, publication and rollback.</summary>
public class TimetableService(
    ChronosDbContext db,
    ProblemBuilder builder,
    CpSatSchedulingEngine cpSat,
    AuditService audit,
    NotificationService notifications,
    ICurrentUser user)
{
    public Task<Timetable?> GetPublishedAsync() =>
        WithSessions().FirstOrDefaultAsync(t => t.Status == TimetableStatus.Published);

    public async Task<Timetable> GetAsync(int id) =>
        await WithSessions().FirstOrDefaultAsync(t => t.Id == id) ?? throw AppException.NotFound("Timetable");

    public Task<List<Timetable>> ListAsync() =>
        db.Timetables.AsNoTracking().OrderByDescending(t => t.VersionNumber).ToListAsync();

    public async Task<GenerateResult> GenerateAsync(string? name, double timeLimitSeconds, int? workers = null)
    {
        var problem = await builder.BuildAsync();
        var result = cpSat.Solve(problem, workers is int w ? new SolveOptions { TimeLimitSeconds = timeLimitSeconds, Workers = w } : new SolveOptions { TimeLimitSeconds = timeLimitSeconds });
        if (!result.IsUsable)
        {
            audit.Record("GenerateFailed", nameof(Timetable), null, string.Join(" ", result.Messages));
            await db.SaveChangesAsync();
            return new GenerateResult(false, result.Status.ToString(), result.Messages, result.ElapsedMilliseconds, null);
        }

        // Never trust a solver blindly: the independent validator must agree.
        var conflicts = ScheduleValidator.Validate(problem, result.Assignment);
        if (ScheduleValidator.HardCount(conflicts) > 0)
            return new GenerateResult(false, "ValidationFailed", conflicts.Select(c => c.Message).ToList(), result.ElapsedMilliseconds, null);

        var version = await NextVersionAsync();
        var timetable = new Timetable
        {
            Name = string.IsNullOrWhiteSpace(name) ? $"Generated exam timetable v{version}" : name.Trim(),
            VersionNumber = version,
            Origin = "Generated",
            CreatedBy = user.Username,
            QualityPenalty = QualityEvaluator.Evaluate(problem, result.Assignment).Total,
            Notes = string.Join(" ", result.Messages),
            Sessions = ToSessions(result.Assignment)
        };
        db.Timetables.Add(timetable);
        await db.SaveChangesAsync();
        audit.Record("Generate", nameof(Timetable), timetable.Id, $"v{version}: {result.Status} in {result.ElapsedMilliseconds} ms, penalty {timetable.QualityPenalty}.");
        await db.SaveChangesAsync();
        return new GenerateResult(true, result.Status.ToString(), result.Messages, result.ElapsedMilliseconds, timetable);
    }

    public async Task<List<Conflict>> ValidateAsync(Timetable timetable)
    {
        var problem = await builder.BuildAsync(timetable);
        return ScheduleValidator.Validate(problem, ProblemBuilder.ToAssignment(timetable.Sessions));
    }

    public async Task<QualityBreakdown> QualityAsync(Timetable timetable)
    {
        var problem = await builder.BuildAsync(timetable);
        return QualityEvaluator.Evaluate(problem, ProblemBuilder.ToAssignment(timetable.Sessions));
    }

    /// <summary>Copies a version into a new editable draft.</summary>
    public async Task<Timetable> CloneAsync(int id, string? name, string origin = "Manual copy")
    {
        var source = await GetAsync(id);
        var version = await NextVersionAsync();
        var copy = new Timetable
        {
            Name = string.IsNullOrWhiteSpace(name) ? $"{source.Name} (copy)" : name.Trim(),
            VersionNumber = version,
            ParentId = source.Id,
            Origin = origin,
            CreatedBy = user.Username,
            QualityPenalty = source.QualityPenalty,
            Sessions = source.Sessions.Select(s => new ScheduledSession
            {
                OfferingId = s.OfferingId, SessionIndex = s.SessionIndex, TimeSlotId = s.TimeSlotId,
                RoomId = s.RoomId, IsLocked = s.IsLocked, IsCompleted = s.IsCompleted
            }).ToList()
        };
        db.Timetables.Add(copy);
        await db.SaveChangesAsync();
        audit.Record("Clone", nameof(Timetable), copy.Id, $"v{version} copied from v{source.VersionNumber}.");
        await db.SaveChangesAsync();
        return copy;
    }

    /// <summary>
    /// Moves one session in a draft. With <paramref name="dryRun"/> nothing is saved: the conflicts the
    /// move would cause are returned, so the UI can warn before the edit is made.
    /// </summary>
    public async Task<List<Conflict>> MoveSessionAsync(int timetableId, int sessionId, int slotId, int roomId, bool dryRun)
    {
        var timetable = await db.Timetables.Include(t => t.Sessions).FirstOrDefaultAsync(t => t.Id == timetableId)
                        ?? throw AppException.NotFound("Timetable");
        if (timetable.Status != TimetableStatus.Draft)
            throw AppException.Conflict("Only draft versions can be edited. Make a draft copy of this version first.");
        var session = timetable.Sessions.FirstOrDefault(s => s.Id == sessionId) ?? throw AppException.NotFound("Session");
        if (session.IsLocked || session.IsCompleted)
            throw AppException.Conflict("This exam is locked or completed. Unlock it before moving it.");
        if (!await db.TimeSlots.AnyAsync(s => s.Id == slotId)) throw AppException.NotFound("Time slot");
        if (!await db.Rooms.AnyAsync(r => r.Id == roomId)) throw AppException.NotFound("Room");

        var (fromSlot, fromRoom) = (session.TimeSlotId, session.RoomId);
        session.TimeSlotId = slotId;
        session.RoomId = roomId;
        var conflicts = await ValidateAsync(timetable);
        if (dryRun)
        {
            db.ChangeTracker.Clear();
            return conflicts;
        }
        timetable.QualityPenalty = (await QualityAsync(timetable)).Total;
        audit.Record("ManualEdit", nameof(ScheduledSession), session.Id,
            $"v{timetable.VersionNumber}: moved from slot {fromSlot}/room {fromRoom} to slot {slotId}/room {roomId}; {ScheduleValidator.HardCount(conflicts)} hard conflict(s).");
        await db.SaveChangesAsync();
        return conflicts;
    }

    public async Task SetFlagsAsync(int timetableId, int sessionId, bool? locked, bool? completed)
    {
        var session = await db.ScheduledSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.TimetableId == timetableId)
                      ?? throw AppException.NotFound("Session");
        var timetable = await db.Timetables.FindAsync(timetableId);
        if (timetable!.Status is TimetableStatus.Archived or TimetableStatus.Rejected)
            throw AppException.Conflict("Archived versions cannot be changed.");
        if (locked is bool l) session.IsLocked = l;
        if (completed is bool c) session.IsCompleted = c;
        audit.Record("SetFlags", nameof(ScheduledSession), sessionId, $"locked={session.IsLocked}, completed={session.IsCompleted}");
        await db.SaveChangesAsync();
    }

    /// <summary>Publishes a draft when it has no hard conflicts. The previous published version is archived.</summary>
    public async Task<PublishResult> PublishAsync(int id, bool notifyAffected = true)
    {
        var timetable = await db.Timetables.Include(t => t.Sessions).FirstOrDefaultAsync(t => t.Id == id)
                        ?? throw AppException.NotFound("Timetable");
        if (timetable.Status != TimetableStatus.Draft)
            throw AppException.Conflict($"Only drafts can be published; this version is {timetable.Status}.");

        var conflicts = await ValidateAsync(timetable);
        if (ScheduleValidator.HardCount(conflicts) > 0)
            return new PublishResult(false, timetable, conflicts);

        var current = await db.Timetables.Include(t => t.Sessions).FirstOrDefaultAsync(t => t.Status == TimetableStatus.Published);
        if (current is not null) current.Status = TimetableStatus.Archived;

        timetable.Status = TimetableStatus.Published;
        timetable.PublishedAt = DateTime.UtcNow;
        timetable.PublishedBy = user.Username;
        timetable.QualityPenalty = (await QualityAsync(timetable)).Total;

        notifications.Broadcast("Timetable published", $"Version {timetable.VersionNumber} ({timetable.Name}) is now the official exam timetable.");
        if (current is not null && notifyAffected)
            await notifications.NotifyAffectedAsync(current, timetable, $"Timetable v{timetable.VersionNumber}: your exams changed");
        audit.Record("Publish", nameof(Timetable), timetable.Id, $"v{timetable.VersionNumber} published" + (current is null ? "." : $", v{current.VersionNumber} archived."));
        await db.SaveChangesAsync();
        return new PublishResult(true, timetable, conflicts);
    }

    /// <summary>Restores an earlier version by copying it into a new version and publishing that, if it is still valid.</summary>
    public async Task<PublishResult> RollbackAsync(int targetId)
    {
        var target = await GetAsync(targetId);
        if (target.Status == TimetableStatus.Published)
            throw AppException.Conflict("This version is already published.");
        var copy = await CloneAsync(targetId, $"Rollback to v{target.VersionNumber}", $"Rollback to v{target.VersionNumber}");
        var result = await PublishAsync(copy.Id);
        audit.Record(result.Published ? "Rollback" : "RollbackBlocked", nameof(Timetable), copy.Id,
            result.Published ? $"Restored v{target.VersionNumber} as v{copy.VersionNumber}."
                             : $"v{target.VersionNumber} conflicts with current constraints; left as draft v{copy.VersionNumber}.");
        await db.SaveChangesAsync();
        return result;
    }

    public async Task DeleteDraftAsync(int id)
    {
        var timetable = await db.Timetables.FindAsync(id) ?? throw AppException.NotFound("Timetable");
        if (timetable.Status == TimetableStatus.Published)
            throw AppException.Conflict("The published timetable cannot be deleted.");
        if (await db.RepairProposals.AnyAsync(p => p.ProposedTimetableId == id && p.Status == ProposalStatus.Pending))
            throw AppException.Conflict("This draft belongs to a pending repair proposal. Reject the proposal instead.");
        db.Timetables.Remove(timetable);
        audit.Record("Delete", nameof(Timetable), id, $"v{timetable.VersionNumber} deleted.");
        await db.SaveChangesAsync();
    }

    public async Task<int> NextVersionAsync() =>
        (await db.Timetables.MaxAsync(t => (int?)t.VersionNumber) ?? 0) + 1;

    public static List<ScheduledSession> ToSessions(IReadOnlyDictionary<string, Placement> assignment, IReadOnlyDictionary<string, ScheduledSession>? flagsFrom = null) =>
        assignment.Select(kv =>
        {
            var parts = kv.Key.Split(':');
            ScheduledSession? old = null;
            flagsFrom?.TryGetValue(kv.Key, out old);
            return new ScheduledSession
            {
                OfferingId = int.Parse(parts[0]),
                SessionIndex = int.Parse(parts[1]),
                TimeSlotId = kv.Value.SlotId,
                RoomId = kv.Value.RoomId,
                IsLocked = old?.IsLocked ?? false,
                IsCompleted = old?.IsCompleted ?? false
            };
        }).ToList();

    private IQueryable<Timetable> WithSessions() =>
        db.Timetables.Include(t => t.Sessions).ThenInclude(s => s.Offering!).ThenInclude(o => o.Course)
            .Include(t => t.Sessions).ThenInclude(s => s.Offering!).ThenInclude(o => o.Section)
            .Include(t => t.Sessions).ThenInclude(s => s.Offering!).ThenInclude(o => o.Faculty)
            .Include(t => t.Sessions).ThenInclude(s => s.TimeSlot)
            .Include(t => t.Sessions).ThenInclude(s => s.Room)
            .AsSplitQuery();
}

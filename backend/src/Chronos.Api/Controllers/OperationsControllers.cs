using Chronos.Api.Contracts;
using Chronos.Domain;
using Chronos.Infrastructure.Data;
using Chronos.Infrastructure.Services;
using Chronos.Scheduling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Chronos.Api.Controllers;

[ApiController]
[Route("api/notifications")]
[Authorize]
public class NotificationsController(ChronosDbContext db, ICurrentUser user) : ControllerBase
{
    private async Task<int?> UserIdAsync() =>
        await db.Users.Where(u => u.Username == user.Username).Select(u => (int?)u.Id).FirstOrDefaultAsync();

    [HttpGet]
    public async Task<IEnumerable<Notification>> Mine()
    {
        var id = await UserIdAsync();
        return await db.Notifications.AsNoTracking().Where(n => n.UserId == null || n.UserId == id)
            .OrderByDescending(n => n.CreatedAt).Take(100).ToListAsync();
    }

    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id)
    {
        var uid = await UserIdAsync();
        var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && (x.UserId == null || x.UserId == uid))
                ?? throw AppException.NotFound("Notification");
        // Broadcasts are shared, so only personal notifications are marked read in the database.
        if (n.UserId is not null) n.IsRead = true;
        await db.SaveChangesAsync();
        return NoContent();
    }
}

[ApiController]
[Route("api/audit")]
[Authorize(Roles = Roles.Staff)]
public class AuditController(ChronosDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IEnumerable<AuditEntry>> List([FromQuery] string? entity, [FromQuery] int take = 200) =>
        await db.AuditEntries.AsNoTracking()
            .Where(a => entity == null || a.Entity == entity)
            .OrderByDescending(a => a.At).Take(Math.Clamp(take, 1, 1000)).ToListAsync();
}

[ApiController]
[Route("api/dashboard")]
[Authorize]
public class DashboardController(ChronosDbContext db, TimetableService timetables) : ControllerBase
{
    [HttpGet]
    public async Task<object> Get()
    {
        var published = await timetables.GetPublishedAsync();
        List<Conflict> conflicts = published is null ? [] : await timetables.ValidateAsync(published);
        var utilisation = published is null ? 0 :
            Math.Round(100.0 * published.Sessions.Count / Math.Max(1, await db.Rooms.CountAsync() * await db.TimeSlots.CountAsync()), 1);
        return new
        {
            counts = new
            {
                rooms = await db.Rooms.CountAsync(),
                faculty = await db.Faculty.CountAsync(),
                sections = await db.Sections.CountAsync(),
                courses = await db.Courses.CountAsync(),
                offerings = await db.Offerings.CountAsync(),
                timeSlots = await db.TimeSlots.CountAsync(),
                sessions = published?.Sessions.Count ?? 0
            },
            published = published is null ? null : TimetableSummaryDto.From(published),
            hardConflicts = ScheduleValidator.HardCount(conflicts),
            softWarnings = conflicts.Count(c => c.Severity == ConflictSeverity.Soft),
            conflictMessages = conflicts.Where(c => c.Severity == ConflictSeverity.Hard).Take(10).Select(c => c.Message),
            activeDisruptions = await db.Disruptions.CountAsync(d => d.IsActive),
            pendingProposals = await db.RepairProposals.CountAsync(p => p.Status == ProposalStatus.Pending),
            drafts = await db.Timetables.CountAsync(t => t.Status == TimetableStatus.Draft),
            versions = await db.Timetables.CountAsync(),
            roomUtilisation = utilisation,
            recentActivity = await db.AuditEntries.AsNoTracking().OrderByDescending(a => a.At).Take(8).ToListAsync()
        };
    }
}

[ApiController]
[Route("api/benchmark")]
[Authorize(Roles = Roles.Staff)]
public class BenchmarkController(TimetableService timetables, ProblemBuilder builder, BenchmarkRunner runner) : ControllerBase
{
    /// <summary>
    /// Runs reproducible random disruption scenarios against the published timetable and compares
    /// the three repair strategies. Nothing is saved.
    /// </summary>
    [HttpPost]
    public async Task<BenchmarkReport> Run(BenchmarkRequest request)
    {
        var published = await timetables.GetPublishedAsync() ?? throw AppException.Conflict("Publish a timetable before running the benchmark.");
        var problem = await builder.BuildAsync(published, includeDisruptions: false);
        var report = await Task.Run(() => runner.Run(problem, ProblemBuilder.ToAssignment(published.Sessions), request.Scenarios, request.Seed, request.TimeLimitSeconds));
        return report;
    }
}

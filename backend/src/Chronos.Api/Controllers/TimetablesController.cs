using Chronos.Api.Contracts;
using Chronos.Domain;
using Chronos.Infrastructure.Services;
using Chronos.Scheduling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Chronos.Api.Controllers;

[ApiController]
[Route("api/timetables")]
[Authorize]
public class TimetablesController(TimetableService timetables, ICurrentUser user, IConfiguration config) : ControllerBase
{
    private bool IsStaff => user.Role is Roles.Admin or Roles.Coordinator;

    [HttpGet]
    [Authorize(Roles = Roles.Staff)]
    public async Task<IEnumerable<TimetableSummaryDto>> List() =>
        (await timetables.ListAsync()).Select(TimetableSummaryDto.From);

    /// <summary>
    /// The official timetable. Faculty see their own classes and students their section's, unless
    /// they filter by another section, faculty member or room (published timetables are public within the university).
    /// </summary>
    [HttpGet("published")]
    public async Task<ActionResult<TimetableDto>> Published([FromQuery] bool mine = false)
    {
        var t = await timetables.GetPublishedAsync();
        if (t is null) return NotFound(new ProblemDetails { Status = 404, Title = "No timetable has been published yet." });
        var sessions = t.Sessions.AsEnumerable();
        if (mine || !IsStaff)
        {
            if (user.FacultyId is int f) sessions = sessions.Where(s => s.Offering!.FacultyId == f);
            else if (user.SectionId is int sec) sessions = sessions.Where(s => s.Offering!.SectionId == sec);
        }
        var conflicts = IsStaff ? (await timetables.ValidateAsync(t)).Select(ConflictDto.From).ToList() : [];
        return new TimetableDto(TimetableSummaryDto.From(t), Order(sessions), conflicts, null);
    }

    [HttpGet("{id:int}")]
    [Authorize(Roles = Roles.Staff)]
    public async Task<TimetableDto> Get(int id)
    {
        var t = await timetables.GetAsync(id);
        var conflicts = await timetables.ValidateAsync(t);
        var quality = await timetables.QualityAsync(t);
        return new TimetableDto(TimetableSummaryDto.From(t), Order(t.Sessions), conflicts.Select(ConflictDto.From).ToList(), quality);
    }

    [HttpPost("generate")]
    [Authorize(Roles = Roles.Staff)]
    public async Task<GenerateResponse> Generate(GenerateRequest request)
    {
        var r = await timetables.GenerateAsync(request.Name, request.TimeLimitSeconds ?? config.GetValue("Solver:TimeLimitSeconds", 15.0));
        return new GenerateResponse(r.Success, r.Status, r.Messages, r.SolveMilliseconds, r.Timetable is null ? null : TimetableSummaryDto.From(r.Timetable));
    }

    [HttpPost("{id:int}/clone")]
    [Authorize(Roles = Roles.Staff)]
    public async Task<TimetableSummaryDto> Clone(int id, CloneRequest request) =>
        TimetableSummaryDto.From(await timetables.CloneAsync(id, request.Name));

    [HttpGet("{id:int}/conflicts")]
    [Authorize(Roles = Roles.Staff)]
    public async Task<IEnumerable<ConflictDto>> Conflicts(int id) =>
        (await timetables.ValidateAsync(await timetables.GetAsync(id))).Select(ConflictDto.From);

    /// <summary>Moves a session in a draft. With dryRun the conflicts are reported and nothing is saved.</summary>
    [HttpPost("{id:int}/sessions/{sessionId:int}/move")]
    [Authorize(Roles = Roles.Staff)]
    public async Task<IEnumerable<ConflictDto>> Move(int id, int sessionId, MoveSessionRequest request) =>
        (await timetables.MoveSessionAsync(id, sessionId, request.SlotId, request.RoomId, request.DryRun)).Select(ConflictDto.From);

    [HttpPatch("{id:int}/sessions/{sessionId:int}")]
    [Authorize(Roles = Roles.Staff)]
    public async Task<IActionResult> SetFlags(int id, int sessionId, SessionFlagsRequest request)
    {
        await timetables.SetFlagsAsync(id, sessionId, request.IsLocked, request.IsCompleted);
        return NoContent();
    }

    [HttpPost("{id:int}/publish")]
    [Authorize(Roles = Roles.Staff)]
    public async Task<ActionResult<PublishResponse>> Publish(int id)
    {
        var r = await timetables.PublishAsync(id);
        var body = new PublishResponse(r.Published, TimetableSummaryDto.From(r.Timetable), r.Conflicts.Select(ConflictDto.From).ToList());
        return r.Published ? body : Conflict(body);
    }

    [HttpPost("{id:int}/rollback")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<PublishResponse>> Rollback(int id)
    {
        var r = await timetables.RollbackAsync(id);
        var body = new PublishResponse(r.Published, TimetableSummaryDto.From(r.Timetable), r.Conflicts.Select(ConflictDto.From).ToList());
        return r.Published ? body : Conflict(body);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Staff)]
    public async Task<IActionResult> Delete(int id)
    {
        await timetables.DeleteDraftAsync(id);
        return NoContent();
    }

    /// <summary>Session-level differences between two versions.</summary>
    [HttpGet("{id:int}/diff/{otherId:int}")]
    [Authorize(Roles = Roles.Staff)]
    public async Task<IEnumerable<ChangeDto>> Diff(int id, int otherId, [FromServices] ProblemBuilder builder, [FromServices] Chronos.Infrastructure.Data.ChronosDbContext db)
    {
        var a = await timetables.GetAsync(id);
        var b = await timetables.GetAsync(otherId);
        var problem = await builder.BuildAsync(includeDisruptions: false);
        var changes = ChangeAnalyzer.Compare(problem.Sessions, ProblemBuilder.ToAssignment(a.Sessions), ProblemBuilder.ToAssignment(b.Sessions));
        return await ChangeMapper.MapAsync(changes.Changes, db);
    }

    private static List<SessionDto> Order(IEnumerable<ScheduledSession> sessions) =>
        sessions.Select(SessionDto.From).OrderBy(s => s.Day).ThenBy(s => s.Period).ThenBy(s => s.SectionCode).ToList();
}

using Chronos.Api.Contracts;
using Chronos.Domain;
using Chronos.Infrastructure.Data;
using Chronos.Infrastructure.Services;
using Chronos.Scheduling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Chronos.Api.Controllers;

public static class ChangeMapper
{
    public static async Task<List<ChangeDto>> MapAsync(IEnumerable<SessionChange> changes, ChronosDbContext db)
    {
        var list = changes.ToList();
        if (list.Count == 0) return [];
        var slots = await db.TimeSlots.AsNoTracking().ToDictionaryAsync(s => s.Id);
        var rooms = await db.Rooms.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Code);
        string? Slot(Placement? p) => p is null ? null : slots.TryGetValue(p.SlotId, out var s) ? s.Label : null;
        string? Room(Placement? p) => p is null ? null : rooms.GetValueOrDefault(p.RoomId);
        return list.Select(c => new ChangeDto(c.SessionKey, c.Label, c.From?.SlotId, Slot(c.From), Room(c.From), c.To?.SlotId, Slot(c.To), Room(c.To), c.TimeChanged, c.RoomChanged)).ToList();
    }
}

[ApiController]
[Route("api/disruptions")]
[Authorize(Roles = Roles.Staff)]
public class DisruptionsController(ChronosDbContext db, TimetableService timetables, AuditService audit, ICurrentUser user, ExamCalendar calendar) : ControllerBase
{
    [HttpGet]
    public async Task<IEnumerable<DisruptionDto>> List()
    {
        var items = await db.Disruptions.AsNoTracking().Include(d => d.Faculty).Include(d => d.Room).Include(d => d.TimeSlot)
            .OrderByDescending(d => d.IsActive).ThenByDescending(d => d.CreatedAt).ToListAsync();
        var slots = await db.TimeSlots.AsNoTracking().ToListAsync();
        var published = await timetables.GetPublishedAsync();
        return items.Select(d => ToDto(d, slots, published));
    }

    [HttpPost]
    public async Task<ActionResult<DisruptionDto>> Create(DisruptionRequest request)
    {
        switch (request.Type)
        {
            case DisruptionType.FacultyAbsence when request.FacultyId is null || !await db.Faculty.AnyAsync(f => f.Id == request.FacultyId):
                throw new AppException("Choose the absent faculty member.");
            case DisruptionType.RoomClosure when request.RoomId is null || !await db.Rooms.AnyAsync(r => r.Id == request.RoomId):
                throw new AppException("Choose the closed room.");
            case DisruptionType.SlotBlocked when request.TimeSlotId is null && request.Day is null:
                throw new AppException("A blocked slot needs a day or a specific time slot.");
        }
        if (request.TimeSlotId is int sid && !await db.TimeSlots.AnyAsync(s => s.Id == sid)) throw new AppException("Unknown time slot.");

        // Dates: a date entered by the user is checked (not in the past, inside the exam week) and
        // turned into the exam-day number the scheduler uses. A day number without a date is
        // checked the same way through its calendar date.
        var day = request.Day;
        DateOnly? date = request.Date;
        if (request.TimeSlotId is int slotId) day = (await db.TimeSlots.FindAsync(slotId))!.Day;
        if (date is DateOnly entered)
        {
            var (resolved, error) = calendar.Resolve(entered);
            if (error is not null) throw new AppException(error);
            if (request.TimeSlotId is not null && day != resolved) throw new AppException($"That sitting is not on {entered:dddd d MMM}.");
            day = resolved;
        }
        else if (day is int d0)
        {
            if (d0 >= ExamCalendar.ExamDays) throw new AppException("There are no exams on that day.");
            if (calendar.DateOf(d0) < calendar.Today) throw new AppException($"The date cannot be in the past ({calendar.Label(d0)} has already passed).");
            date = calendar.DateOf(d0);
        }

        var d = new Disruption
        {
            Type = request.Type,
            FacultyId = request.Type == DisruptionType.FacultyAbsence ? request.FacultyId : null,
            RoomId = request.Type == DisruptionType.RoomClosure ? request.RoomId : null,
            Day = request.TimeSlotId is null ? day : null,
            TimeSlotId = request.TimeSlotId,
            Date = date,
            Week = request.Week,
            Reason = request.Reason.Trim(),
            CreatedBy = user.Username
        };
        db.Disruptions.Add(d);
        await db.SaveChangesAsync();
        audit.Record("Create", nameof(Disruption), d.Id, $"{d.Type}: {d.Reason}");
        await db.SaveChangesAsync();
        await db.Entry(d).Reference(x => x.Faculty).LoadAsync();
        await db.Entry(d).Reference(x => x.Room).LoadAsync();
        await db.Entry(d).Reference(x => x.TimeSlot).LoadAsync();
        return ToDto(d, await db.TimeSlots.AsNoTracking().ToListAsync(), await timetables.GetPublishedAsync());
    }

    [HttpPost("{id:int}/resolve")]
    public async Task<IActionResult> Resolve(int id)
    {
        var d = await db.Disruptions.FindAsync(id) ?? throw AppException.NotFound("Disruption");
        d.IsActive = false;
        audit.Record("Resolve", nameof(Disruption), id, d.Reason);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var d = await db.Disruptions.FindAsync(id) ?? throw AppException.NotFound("Disruption");
        db.Disruptions.Remove(d);
        audit.Record("Delete", nameof(Disruption), id, d.Reason);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private DisruptionDto ToDto(Disruption d, List<TimeSlot> slots, Timetable? published)
    {
        var affectedSlots = ProblemBuilder.AffectedSlots(d, slots).ToHashSet();
        var affected = published?.Sessions.Count(s => !s.IsCompleted && affectedSlots.Contains(s.TimeSlotId) && d.Type switch
        {
            DisruptionType.FacultyAbsence => s.Offering?.FacultyId == d.FacultyId,
            DisruptionType.RoomClosure => s.RoomId == d.RoomId,
            _ => true
        }) ?? 0;
        return new DisruptionDto(d.Id, d.Type, d.FacultyId, d.Faculty?.Name, d.RoomId, d.Room?.Code, d.Day, d.TimeSlotId,
            d.TimeSlot?.Label, d.Week, d.Reason, d.IsActive, d.CreatedAt, d.CreatedBy, affected,
            d.Date ?? (d.Day is int dd ? calendar.DateOf(dd) : d.TimeSlot is not null ? calendar.DateOf(d.TimeSlot.Day) : null));
    }
}

[ApiController]
[Route("api/repairs")]
[Authorize(Roles = Roles.Staff)]
public class RepairsController(RepairService repairs, ChronosDbContext db, IConfiguration config) : ControllerBase
{
    [HttpPost]
    public Task<RepairBatch> Find(FindRepairsRequest request) =>
        repairs.FindRepairsAsync(request.Week, request.TimeLimitSeconds ?? config.GetValue("Solver:TimeLimitSeconds", 15.0), request.Strategies);

    [HttpGet]
    public Task<List<RepairBatch>> Batches() => repairs.ListBatchesAsync();

    [HttpGet("batch/{batchId:guid}")]
    public Task<RepairBatch> Batch(Guid batchId) => repairs.GetBatchAsync(batchId);

    [HttpGet("{id:int}")]
    public async Task<ProposalDetailDto> Proposal(int id)
    {
        var detail = await repairs.GetProposalAsync(id);
        return new ProposalDetailDto(detail.Proposal, await ChangeMapper.MapAsync(detail.Changes, db));
    }

    [HttpPost("{id:int}/approve")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<PublishResponse> Approve(int id)
    {
        var r = await repairs.ApproveAsync(id);
        return new PublishResponse(r.Published, TimetableSummaryDto.From(r.Timetable), r.Conflicts.Select(ConflictDto.From).ToList());
    }

    [HttpPost("{id:int}/reject")]
    public async Task<IActionResult> Reject(int id)
    {
        await repairs.RejectAsync(id);
        return NoContent();
    }
}

/// <summary>Real calendar dates of the exam week, for the timetable headers and date pickers.</summary>
[ApiController]
[Route("api/calendar")]
[AllowAnonymous]
public class CalendarController(ExamCalendar calendar) : ControllerBase
{
    [HttpGet]
    public ExamCalendarDto Get() => new(calendar.WeekStart, calendar.WeekEnd, calendar.Today,
        Enumerable.Range(0, ExamCalendar.ExamDays).Select(calendar.DateOf).ToList());
}

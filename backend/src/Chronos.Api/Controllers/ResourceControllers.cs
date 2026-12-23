using Chronos.Api.Contracts;
using Chronos.Domain;
using Chronos.Infrastructure.Data;
using Chronos.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Chronos.Api.Controllers;

/// <summary>
/// Shared create/read/update/delete for academic resources. Everyone signed in can read;
/// only administrators and coordinators can change. Every change is audited.
/// </summary>
[ApiController]
[Authorize]
public abstract class ResourceController<T>(ChronosDbContext db, AuditService audit) : ControllerBase where T : class
{
    protected ChronosDbContext Db => db;
    protected virtual IQueryable<T> Query() => db.Set<T>().AsNoTracking();
    protected abstract int IdOf(T entity);
    protected abstract void SetId(T entity, int id);
    protected abstract string Describe(T entity);
    /// <summary>Business rules beyond data annotations. Throw <see cref="AppException"/> to reject.</summary>
    protected virtual Task ValidateAsync(T entity) => Task.CompletedTask;

    [HttpGet]
    public virtual async Task<IEnumerable<T>> List() => await Query().ToListAsync();

    [HttpGet("{id:int}")]
    public async Task<ActionResult<T>> Get(int id) =>
        (await Query().ToListAsync()).FirstOrDefault(e => IdOf(e) == id) is { } e ? e : throw AppException.NotFound(typeof(T).Name);

    [HttpPost]
    [Authorize(Roles = Roles.Staff)]
    public async Task<ActionResult<T>> Create(T entity)
    {
        SetId(entity, 0);
        await ValidateAsync(entity);
        db.Set<T>().Add(entity);
        await db.SaveChangesAsync();
        audit.Record("Create", typeof(T).Name, IdOf(entity), Describe(entity));
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = IdOf(entity) }, entity);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.Staff)]
    public async Task<ActionResult<T>> Update(int id, T entity)
    {
        if (await db.Set<T>().FindAsync(id) is not { } existing) throw AppException.NotFound(typeof(T).Name);
        SetId(entity, id);
        await ValidateAsync(entity);
        db.Entry(existing).CurrentValues.SetValues(entity);
        audit.Record("Update", typeof(T).Name, id, Describe(entity));
        await db.SaveChangesAsync();
        return entity;
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Staff)]
    public async Task<IActionResult> Delete(int id)
    {
        if (await db.Set<T>().FindAsync(id) is not { } existing) throw AppException.NotFound(typeof(T).Name);
        db.Set<T>().Remove(existing);
        audit.Record("Delete", typeof(T).Name, id, Describe(existing));
        await db.SaveChangesAsync();
        return NoContent();
    }

    protected static void Require(bool condition, string message)
    {
        if (!condition) throw new AppException(message);
    }
}

[Route("api/rooms")]
public class RoomsController(ChronosDbContext db, AuditService audit) : ResourceController<Room>(db, audit)
{
    protected override IQueryable<Room> Query() => base.Query().OrderBy(r => r.Code);
    protected override int IdOf(Room e) => e.Id;
    protected override void SetId(Room e, int id) => e.Id = id;
    protected override string Describe(Room e) => $"{e.Code} ({e.Type}, {e.Capacity} seats)";
    protected override async Task ValidateAsync(Room e)
    {
        Require(!string.IsNullOrWhiteSpace(e.Code), "Room code is required.");
        Require(e.Capacity is > 0 and <= 1000, "Capacity must be between 1 and 1000.");
        e.Code = e.Code.Trim().ToUpper();
        Require(!await Db.Rooms.AnyAsync(r => r.Code == e.Code && r.Id != e.Id), $"Room {e.Code} already exists.");
    }
}

[Route("api/timeslots")]
public class TimeSlotsController(ChronosDbContext db, AuditService audit) : ResourceController<TimeSlot>(db, audit)
{
    protected override IQueryable<TimeSlot> Query() => base.Query().OrderBy(s => s.Day).ThenBy(s => s.Period);
    protected override int IdOf(TimeSlot e) => e.Id;
    protected override void SetId(TimeSlot e, int id) => e.Id = id;
    protected override string Describe(TimeSlot e) => e.Label;
    protected override async Task ValidateAsync(TimeSlot e)
    {
        Require(e.Day is >= 0 and <= 6, "Day must be 0 (Monday) to 6 (Sunday).");
        Require(e.Period is >= 1 and <= 12, "Period must be between 1 and 12.");
        Require(e.End > e.Start, "End time must be after start time.");
        Require(!await Db.TimeSlots.AnyAsync(s => s.Day == e.Day && s.Period == e.Period && s.Id != e.Id), "That day and period already exist.");
    }
}

[Route("api/sections")]
public class SectionsController(ChronosDbContext db, AuditService audit) : ResourceController<Section>(db, audit)
{
    protected override IQueryable<Section> Query() => base.Query().OrderBy(s => s.Code);
    protected override int IdOf(Section e) => e.Id;
    protected override void SetId(Section e, int id) => e.Id = id;
    protected override string Describe(Section e) => $"{e.Code} ({e.StudentCount} students)";
    protected override async Task ValidateAsync(Section e)
    {
        Require(!string.IsNullOrWhiteSpace(e.Code), "Section code is required.");
        Require(e.StudentCount is > 0 and <= 500, "Student count must be between 1 and 500.");
        Require(e.Semester is >= 1 and <= 12, "Semester must be between 1 and 12.");
        e.Code = e.Code.Trim().ToUpper();
        Require(!await Db.Sections.AnyAsync(s => s.Code == e.Code && s.Id != e.Id), $"Section {e.Code} already exists.");
    }
}

[Route("api/courses")]
public class CoursesController(ChronosDbContext db, AuditService audit) : ResourceController<Course>(db, audit)
{
    protected override IQueryable<Course> Query() => base.Query().OrderBy(c => c.Code);
    protected override int IdOf(Course e) => e.Id;
    protected override void SetId(Course e, int id) => e.Id = id;
    protected override string Describe(Course e) => $"{e.Code} {e.Title}";
    protected override async Task ValidateAsync(Course e)
    {
        Require(!string.IsNullOrWhiteSpace(e.Code) && !string.IsNullOrWhiteSpace(e.Title), "Course code and title are required.");
        Require(e.CreditHours is >= 1 and <= 6, "Credit hours must be between 1 and 6.");
        e.Code = e.Code.Trim().ToUpper();
        Require(!await Db.Courses.AnyAsync(c => c.Code == e.Code && c.Id != e.Id), $"Course {e.Code} already exists.");
    }
}

[Route("api/faculty")]
public class FacultyController(ChronosDbContext db, AuditService audit) : ResourceController<Faculty>(db, audit)
{
    protected override IQueryable<Faculty> Query() =>
        base.Query().Include(f => f.Unavailability).Include(f => f.Preferences).OrderBy(f => f.Name);
    protected override int IdOf(Faculty e) => e.Id;
    protected override void SetId(Faculty e, int id) => e.Id = id;
    protected override string Describe(Faculty e) => e.Name;
    protected override Task ValidateAsync(Faculty e)
    {
        Require(!string.IsNullOrWhiteSpace(e.Name), "Name is required.");
        Require(e.MaxSessionsPerDay is >= 1 and <= 8, "Daily limit must be between 1 and 8.");
        // Availability is edited through its own endpoint.
        e.Unavailability = [];
        e.Preferences = [];
        return Task.CompletedTask;
    }

    /// <summary>Replaces a faculty member's hard unavailability and soft preferences.</summary>
    [HttpPut("{id:int}/availability")]
    [Authorize(Roles = Roles.Staff)]
    public async Task<ActionResult<Faculty>> SetAvailability(int id, AvailabilityRequest request, [FromServices] AuditService log)
    {
        var faculty = await Db.Faculty.Include(f => f.Unavailability).Include(f => f.Preferences).FirstOrDefaultAsync(f => f.Id == id)
                      ?? throw AppException.NotFound("Faculty member");
        var slotIds = await Db.TimeSlots.Select(s => s.Id).ToListAsync();
        Require(request.UnavailableSlotIds.All(slotIds.Contains) && request.Preferences.All(p => slotIds.Contains(p.SlotId)), "Unknown time slot.");

        faculty.Unavailability.Clear();
        faculty.Preferences.Clear();
        foreach (var s in request.UnavailableSlotIds.Distinct())
            faculty.Unavailability.Add(new FacultyUnavailability { FacultyId = id, TimeSlotId = s });
        foreach (var p in request.Preferences.Where(p => p.Weight != 0 && !request.UnavailableSlotIds.Contains(p.SlotId)).DistinctBy(p => p.SlotId))
            faculty.Preferences.Add(new FacultyPreference { FacultyId = id, TimeSlotId = p.SlotId, Weight = p.Weight });
        log.Record("SetAvailability", nameof(Faculty), id, $"{faculty.Unavailability.Count} unavailable slot(s), {faculty.Preferences.Count} preference(s).");
        await Db.SaveChangesAsync();
        return faculty;
    }
}

[Route("api/offerings")]
public class OfferingsController(ChronosDbContext db, AuditService audit) : ResourceController<CourseOffering>(db, audit)
{
    protected override IQueryable<CourseOffering> Query() =>
        base.Query().Include(o => o.Course).Include(o => o.Section).Include(o => o.Faculty)
            .OrderBy(o => o.Section!.Code).ThenBy(o => o.Course!.Code);
    protected override int IdOf(CourseOffering e) => e.Id;
    protected override void SetId(CourseOffering e, int id) => e.Id = id;
    protected override string Describe(CourseOffering e) => $"course {e.CourseId} for section {e.SectionId} by faculty {e.FacultyId}, {e.SessionsPerWeek}/week";
    protected override async Task ValidateAsync(CourseOffering e)
    {
        e.Course = null; e.Section = null; e.Faculty = null;
        Require(e.SessionsPerWeek is >= 1 and <= 5, "Exam papers per offering must be between 1 and 5.");
        Require(await Db.Courses.AnyAsync(c => c.Id == e.CourseId), "Unknown course.");
        Require(await Db.Sections.AnyAsync(s => s.Id == e.SectionId), "Unknown section.");
        Require(await Db.Faculty.AnyAsync(f => f.Id == e.FacultyId), "Unknown faculty member.");
        Require(!await Db.Offerings.AnyAsync(o => o.CourseId == e.CourseId && o.SectionId == e.SectionId && o.Id != e.Id),
            "This course is already offered to that section.");
    }
}

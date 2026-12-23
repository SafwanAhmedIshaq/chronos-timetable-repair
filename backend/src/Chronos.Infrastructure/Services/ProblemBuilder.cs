using Chronos.Domain;
using Chronos.Infrastructure.Data;
using Chronos.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace Chronos.Infrastructure.Services;

/// <summary>Translates database state into the solver-independent <see cref="ScheduleProblem"/>.</summary>
public class ProblemBuilder(ChronosDbContext db)
{
    public async Task<ScheduleProblem> BuildAsync(Timetable? baseline = null, bool includeDisruptions = true, int? week = null, ScheduleWeights? weights = null)
    {
        var slots = await db.TimeSlots.AsNoTracking().OrderBy(s => s.Day).ThenBy(s => s.Period).ToListAsync();
        var rooms = await db.Rooms.AsNoTracking().OrderBy(r => r.Code).ToListAsync();
        var offerings = await db.Offerings.AsNoTracking().Include(o => o.Course).Include(o => o.Section).OrderBy(o => o.Id).ToListAsync();
        var faculty = await db.Faculty.AsNoTracking().Include(f => f.Unavailability).Include(f => f.Preferences).ToListAsync();

        var problem = new ScheduleProblem
        {
            Slots = slots.Select(s => new SlotInfo(s.Id, s.Day, s.Period)).ToList(),
            Rooms = rooms.Select(r => new RoomInfo(r.Id, r.Code, r.Capacity, r.Type)).ToList(),
            Sessions = offerings.SelectMany(o => Enumerable.Range(0, o.SessionsPerWeek).Select(i => new SessionRequest(
                o.Id, i, o.FacultyId, o.SectionId, o.Section!.StudentCount, o.Course!.RequiredRoomType,
                o.SessionsPerWeek > 1 ? $"{o.Course.Code} {o.Section.Code} #{i + 1}" : $"{o.Course.Code} {o.Section.Code}"))).ToList(),
            FacultyUnavailable = faculty.SelectMany(f => f.Unavailability.Select(u => (f.Id, u.TimeSlotId))).ToHashSet(),
            FacultyPreferences = faculty.SelectMany(f => f.Preferences).ToDictionary(p => (p.FacultyId, p.TimeSlotId), p => p.Weight),
            FacultyMaxPerDay = faculty.ToDictionary(f => f.Id, f => f.MaxSessionsPerDay),
            Weights = weights ?? new ScheduleWeights()
        };

        if (includeDisruptions)
        {
            var disruptions = await db.Disruptions.AsNoTracking()
                .Where(d => d.IsActive && (week == null || d.Week == null || d.Week == week)).ToListAsync();
            ApplyDisruptions(problem, disruptions, slots);
        }

        if (baseline is not null)
        {
            var validKeys = problem.Sessions.Select(s => s.Key).ToHashSet();
            foreach (var s in baseline.Sessions)
            {
                var key = SessionRequest.MakeKey(s.OfferingId, s.SessionIndex);
                if (!validKeys.Contains(key)) continue;
                problem.Baseline[key] = new Placement(s.TimeSlotId, s.RoomId);
                if (s.IsLocked || s.IsCompleted)
                    problem.Fixed[key] = new FixedPlacement(s.TimeSlotId, s.RoomId, s.IsCompleted);
            }
        }
        return problem;
    }

    public static void ApplyDisruptions(ScheduleProblem problem, IEnumerable<Disruption> disruptions, IReadOnlyList<TimeSlot> slots)
    {
        foreach (var d in disruptions)
        {
            var affected = AffectedSlots(d, slots).ToList();
            switch (d.Type)
            {
                case DisruptionType.FacultyAbsence when d.FacultyId is int f:
                    foreach (var t in affected) problem.FacultyUnavailable.Add((f, t));
                    break;
                case DisruptionType.RoomClosure when d.RoomId is int r:
                    foreach (var t in affected) problem.RoomUnavailable.Add((r, t));
                    break;
                case DisruptionType.SlotBlocked:
                    foreach (var t in affected)
                        foreach (var room in problem.Rooms)
                            problem.RoomUnavailable.Add((room.Id, t));
                    break;
            }
        }
    }

    public static IEnumerable<int> AffectedSlots(Disruption d, IReadOnlyList<TimeSlot> slots)
    {
        if (d.TimeSlotId is int id) return [id];
        return slots.Where(s => d.Day is null || s.Day == d.Day).Select(s => s.Id);
    }

    public static Dictionary<string, Placement> ToAssignment(IEnumerable<ScheduledSession> sessions) =>
        sessions.ToDictionary(s => SessionRequest.MakeKey(s.OfferingId, s.SessionIndex), s => new Placement(s.TimeSlotId, s.RoomId));
}

using Chronos.Domain;

namespace Chronos.Scheduling;

public enum ConflictType
{
    Unassigned,
    UnknownSlotOrRoom,
    RoomClash,
    FacultyClash,
    SectionClash,
    RoomCapacity,
    RoomType,
    FacultyUnavailable,
    RoomUnavailable,
    LockedMoved,
    SameDayRepeat,
    FacultyOverload
}

public enum ConflictSeverity
{
    Hard,
    Soft
}

public sealed record Conflict(ConflictType Type, ConflictSeverity Severity, string Message, IReadOnlyList<string> SessionKeys);

/// <summary>
/// Checks a schedule against every hard constraint without using the solver. It is used for
/// manual edits, before publishing, and to double-check every solver result.
/// </summary>
public static class ScheduleValidator
{
    public static List<Conflict> Validate(ScheduleProblem problem, IReadOnlyDictionary<string, Placement> assignment)
    {
        var conflicts = new List<Conflict>();
        var slots = problem.Slots.ToDictionary(s => s.Id);
        var rooms = problem.Rooms.ToDictionary(r => r.Id);
        var placed = new List<(SessionRequest Session, Placement Placement, SlotInfo Slot, RoomInfo Room)>();

        foreach (var session in problem.Sessions)
        {
            if (!assignment.TryGetValue(session.Key, out var p))
            {
                conflicts.Add(Hard(ConflictType.Unassigned, $"{session.Label} has no slot or room.", session.Key));
                continue;
            }
            if (!slots.TryGetValue(p.SlotId, out var slot) || !rooms.TryGetValue(p.RoomId, out var room))
            {
                conflicts.Add(Hard(ConflictType.UnknownSlotOrRoom, $"{session.Label} refers to a slot or room that does not exist.", session.Key));
                continue;
            }
            placed.Add((session, p, slot, room));

            problem.Fixed.TryGetValue(session.Key, out var fix);
            if (fix is not null && fix.ToPlacement() != p)
                conflicts.Add(Hard(ConflictType.LockedMoved, $"{session.Label} is locked or completed but was moved.", session.Key));

            if (room.Capacity < session.StudentCount)
                conflicts.Add(Hard(ConflictType.RoomCapacity, $"{session.Label}: room {room.Code} seats {room.Capacity}, section has {session.StudentCount}.", session.Key));
            if (room.Type != session.RoomType)
                conflicts.Add(Hard(ConflictType.RoomType, $"{session.Label} needs a {session.RoomType} room but {room.Code} is a {room.Type} room.", session.Key));

            // A completed session already happened, so a later disruption cannot invalidate it.
            var completed = fix?.Completed == true;
            if (!completed && problem.FacultyUnavailable.Contains((session.FacultyId, p.SlotId)))
                conflicts.Add(Hard(ConflictType.FacultyUnavailable, $"{session.Label}: the invigilator is unavailable in this sitting.", session.Key));
            if (!completed && problem.RoomUnavailable.Contains((p.RoomId, p.SlotId)))
                conflicts.Add(Hard(ConflictType.RoomUnavailable, $"{session.Label}: room {room.Code} is closed in this sitting.", session.Key));
        }

        AddClashes(conflicts, placed, x => (x.Placement.SlotId, x.Placement.RoomId), ConflictType.RoomClash,
            g => $"Room {g.First().Room.Code} is double-booked");
        AddClashes(conflicts, placed, x => (x.Placement.SlotId, x.Session.FacultyId), ConflictType.FacultyClash,
            g => "An invigilator is assigned to two exams at once");
        AddClashes(conflicts, placed, x => (x.Placement.SlotId, x.Session.SectionId), ConflictType.SectionClash,
            g => "A section has two exams at the same time (student clash)");

        // Soft constraints, reported as warnings.
        foreach (var g in placed.GroupBy(x => (x.Session.SectionId, x.Slot.Day)).Where(g => g.Count() > 1))
            conflicts.Add(new Conflict(ConflictType.SameDayRepeat, ConflictSeverity.Soft,
                $"A section sits {g.Count()} exams on {TimeSlot.DayNames[g.Key.Day]}: {string.Join(", ", g.Select(x => x.Session.Label.Split(" #")[0]))}.",
                g.Select(x => x.Session.Key).ToList()));
        foreach (var g in placed.GroupBy(x => (x.Session.FacultyId, x.Slot.Day)))
        {
            var max = problem.FacultyMaxPerDay.GetValueOrDefault(g.Key.FacultyId, int.MaxValue);
            if (g.Count() > max)
                conflicts.Add(new Conflict(ConflictType.FacultyOverload, ConflictSeverity.Soft,
                    $"An invigilator has {g.Count()} exams on {TimeSlot.DayNames[g.Key.Day]} (limit {max}).",
                    g.Select(x => x.Session.Key).ToList()));
        }

        return conflicts;
    }

    public static int HardCount(IEnumerable<Conflict> conflicts) => conflicts.Count(c => c.Severity == ConflictSeverity.Hard);

    private static void AddClashes<TKey>(
        List<Conflict> conflicts,
        List<(SessionRequest Session, Placement Placement, SlotInfo Slot, RoomInfo Room)> placed,
        Func<(SessionRequest Session, Placement Placement, SlotInfo Slot, RoomInfo Room), TKey> key,
        ConflictType type,
        Func<IGrouping<TKey, (SessionRequest Session, Placement Placement, SlotInfo Slot, RoomInfo Room)>, string> describe)
    {
        foreach (var g in placed.GroupBy(key).Where(g => g.Count() > 1))
        {
            var slot = g.First().Slot;
            var labels = string.Join(", ", g.Select(x => x.Session.Label));
            conflicts.Add(new Conflict(type, ConflictSeverity.Hard,
                $"{describe(g)} on {TimeSlot.DayNames[slot.Day]} sitting {slot.Period}: {labels}.",
                g.Select(x => x.Session.Key).ToList()));
        }
    }

    private static Conflict Hard(ConflictType type, string message, string key) =>
        new(type, ConflictSeverity.Hard, message, [key]);
}

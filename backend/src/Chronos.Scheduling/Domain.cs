namespace Chronos.Scheduling;

/// <summary>Unary feasibility: which (slot, room) pairs could hold a session on their own.</summary>
public static class Domain
{
    public static IEnumerable<(int SlotId, int RoomId)> AllowedPlacements(ScheduleProblem problem, SessionRequest s)
    {
        if (problem.Fixed.TryGetValue(s.Key, out var fix))
        {
            yield return (fix.SlotId, fix.RoomId);
            yield break;
        }
        foreach (var slot in problem.Slots)
        {
            if (problem.FacultyUnavailable.Contains((s.FacultyId, slot.Id))) continue;
            foreach (var room in problem.Rooms)
            {
                if (room.Type != s.RoomType || room.Capacity < s.StudentCount) continue;
                if (problem.RoomUnavailable.Contains((room.Id, slot.Id))) continue;
                yield return (slot.Id, room.Id);
            }
        }
    }
}

/// <summary>
/// Cheap checks run before the solver, so an impossible request gets a message a person can act
/// on instead of a bare "infeasible".
/// </summary>
public static class InfeasibilityDiagnostics
{
    public static List<string> Check(ScheduleProblem problem)
    {
        var messages = new List<string>();
        if (problem.Slots.Count == 0) messages.Add("No time slots are defined.");
        if (problem.Rooms.Count == 0) messages.Add("No rooms are defined.");
        if (messages.Count > 0) return messages;

        foreach (var s in problem.Sessions)
        {
            if (problem.Fixed.TryGetValue(s.Key, out var fix) && !fix.Completed)
            {
                if (problem.FacultyUnavailable.Contains((s.FacultyId, fix.SlotId)))
                    messages.Add($"{s.Label} is locked in a slot where its faculty member is unavailable. Unlock it to allow a repair.");
                if (problem.RoomUnavailable.Contains((fix.RoomId, fix.SlotId)))
                    messages.Add($"{s.Label} is locked in a room that is closed. Unlock it to allow a repair.");
            }
            else if (!Domain.AllowedPlacements(problem, s).Any())
            {
                messages.Add($"{s.Label} has no possible slot and room (check room capacity, room type and faculty availability).");
            }
        }

        foreach (var g in problem.Sessions.GroupBy(s => s.FacultyId))
        {
            var free = problem.Slots.Count(t => !problem.FacultyUnavailable.Contains((g.Key, t.Id)));
            if (g.Count() > free)
                messages.Add($"A faculty member must teach {g.Count()} sessions but is available in only {free} slots ({g.First().Label.Split(" #")[0]} …).");
        }
        foreach (var g in problem.Sessions.GroupBy(s => s.SectionId))
            if (g.Count() > problem.Slots.Count)
                messages.Add($"A section needs {g.Count()} sessions but the week has only {problem.Slots.Count} slots.");

        foreach (var g in problem.Sessions.GroupBy(s => s.RoomType))
        {
            var capacity = problem.Rooms.Where(r => r.Type == g.Key)
                .Sum(r => problem.Slots.Count(t => !problem.RoomUnavailable.Contains((r.Id, t.Id))));
            if (g.Count() > capacity)
                messages.Add($"{g.Count()} {g.Key} sessions need placing but only {capacity} {g.Key} room-slots are open.");
        }
        return messages.Distinct().ToList();
    }
}

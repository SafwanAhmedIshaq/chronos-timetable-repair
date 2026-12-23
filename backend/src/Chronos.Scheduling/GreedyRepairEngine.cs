using System.Diagnostics;

namespace Chronos.Scheduling;

/// <summary>
/// Baseline for the evaluation: keeps every session that is still valid and moves each broken
/// session to the first free (slot, room), searching the same slot first, then the same day,
/// then the rest of the week. It never backtracks, so it is fast but can fail, or disrupt more,
/// where CP-SAT succeeds.
/// </summary>
public sealed class GreedyRepairEngine : ISchedulingEngine
{
    public string Name => "Greedy";

    public ScheduleResult Solve(ScheduleProblem problem, SolveOptions options)
    {
        var watch = Stopwatch.StartNew();
        var slots = problem.Slots.ToDictionary(s => s.Id);
        var roomBusy = new HashSet<(int Slot, int Room)>();
        var facultyBusy = new HashSet<(int Slot, int Faculty)>();
        var sectionBusy = new HashSet<(int Slot, int Section)>();
        var offeringDays = new HashSet<(int Offering, int Day)>();
        var assignment = new Dictionary<string, Placement>();
        var broken = new List<SessionRequest>();

        bool Free(SessionRequest s, int slot, int room) =>
            !roomBusy.Contains((slot, room)) && !facultyBusy.Contains((slot, s.FacultyId)) && !sectionBusy.Contains((slot, s.SectionId));

        void Place(SessionRequest s, Placement p)
        {
            assignment[s.Key] = p;
            roomBusy.Add((p.SlotId, p.RoomId));
            facultyBusy.Add((p.SlotId, s.FacultyId));
            sectionBusy.Add((p.SlotId, s.SectionId));
            offeringDays.Add((s.OfferingId, slots[p.SlotId].Day));
        }

        // Fixed sessions first, then sessions whose baseline placement is still valid.
        var ordered = problem.Sessions.OrderByDescending(s => problem.Fixed.ContainsKey(s.Key)).ToList();
        foreach (var s in ordered)
        {
            Placement? current = problem.Fixed.TryGetValue(s.Key, out var f) ? f.ToPlacement()
                : problem.Baseline.GetValueOrDefault(s.Key);
            var allowed = Domain.AllowedPlacements(problem, s).ToHashSet();
            if (current is not null && allowed.Contains((current.SlotId, current.RoomId)) && Free(s, current.SlotId, current.RoomId))
                Place(s, current);
            else if (problem.Fixed.ContainsKey(s.Key))
                return Fail(watch, $"{s.Label} is locked but its placement is no longer valid.");
            else
                broken.Add(s);
        }

        foreach (var s in broken)
        {
            var origin = problem.Baseline.GetValueOrDefault(s.Key);
            var originDay = origin is null ? -1 : slots[origin.SlotId].Day;
            var candidates = Domain.AllowedPlacements(problem, s)
                .Where(c => Free(s, c.SlotId, c.RoomId))
                .OrderBy(c => origin is not null && c.SlotId == origin.SlotId ? 0 : slots[c.SlotId].Day == originDay ? 1 : 2)
                .ThenBy(c => offeringDays.Contains((s.OfferingId, slots[c.SlotId].Day)) ? 1 : 0)
                .ThenBy(c => origin is not null && c.RoomId == origin.RoomId ? 0 : 1)
                .ThenBy(c => slots[c.SlotId].Day).ThenBy(c => slots[c.SlotId].Period)
                .ToList();
            if (candidates.Count == 0)
                return Fail(watch, $"Greedy repair could not find a free slot and room for {s.Label}.");
            Place(s, new Placement(candidates[0].SlotId, candidates[0].RoomId));
        }

        watch.Stop();
        return new ScheduleResult
        {
            Status = SolveStatus.Feasible,
            Assignment = assignment,
            Engine = Name,
            ElapsedMilliseconds = watch.ElapsedMilliseconds,
            Messages = [$"Greedy repair moved {broken.Count} affected session(s) in {watch.ElapsedMilliseconds} ms."]
        };
    }

    private ScheduleResult Fail(Stopwatch watch, string message)
    {
        watch.Stop();
        return new ScheduleResult { Status = SolveStatus.Infeasible, Engine = Name, ElapsedMilliseconds = watch.ElapsedMilliseconds, Messages = [message] };
    }
}

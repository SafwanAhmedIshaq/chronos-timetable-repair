namespace Chronos.Scheduling;

public sealed record QualityBreakdown(int SameDayRepeats, int FacultyOverload, int LatePeriodSessions, int PreferenceScore, double Total);

/// <summary>Scores a schedule on the soft constraints. Lower is better. Uses the same terms as the CP-SAT objective.</summary>
public static class QualityEvaluator
{
    public static QualityBreakdown Evaluate(ScheduleProblem problem, IReadOnlyDictionary<string, Placement> assignment)
    {
        var w = problem.Weights;
        var slots = problem.Slots.ToDictionary(s => s.Id);
        var placed = problem.Sessions
            .Where(s => assignment.ContainsKey(s.Key) && slots.ContainsKey(assignment[s.Key].SlotId))
            .Select(s => (Session: s, Slot: slots[assignment[s.Key].SlotId]))
            .ToList();

        var repeats = placed.GroupBy(x => (x.Session.OfferingId, x.Slot.Day)).Sum(g => Math.Max(0, g.Count() - 1));
        var overload = placed.GroupBy(x => (x.Session.FacultyId, x.Slot.Day))
            .Sum(g => Math.Max(0, g.Count() - problem.FacultyMaxPerDay.GetValueOrDefault(g.Key.FacultyId, int.MaxValue)));
        var late = placed.Count(x => x.Slot.Period == problem.LastPeriodOf(x.Slot.Day));
        // Preference weights: negative = avoid, which costs; positive = prefer, which earns a bonus.
        var pref = placed.Sum(x => -problem.FacultyPreferences.GetValueOrDefault((x.Session.FacultyId, x.Slot.Id), 0));

        var total = repeats * w.SameDayRepeat + overload * w.FacultyOverload + late * w.LatePeriod + pref * w.Preference;
        return new QualityBreakdown(repeats, overload, late, pref, total);
    }
}

public sealed record SessionChange(string SessionKey, string Label, Placement? From, Placement? To, bool TimeChanged, bool RoomChanged);

public sealed record ChangeSummary(int TimeChanges, int RoomChanges, int SessionsMoved, IReadOnlyList<SessionChange> Changes);

/// <summary>Measures how much a proposed schedule disturbs the current one.</summary>
public static class ChangeAnalyzer
{
    public static ChangeSummary Compare(
        IEnumerable<SessionRequest> sessions,
        IReadOnlyDictionary<string, Placement> before,
        IReadOnlyDictionary<string, Placement> after)
    {
        var changes = new List<SessionChange>();
        foreach (var s in sessions)
        {
            before.TryGetValue(s.Key, out var from);
            after.TryGetValue(s.Key, out var to);
            if (from == to) continue;
            var timeChanged = from?.SlotId != to?.SlotId;
            var roomChanged = from?.RoomId != to?.RoomId;
            changes.Add(new SessionChange(s.Key, s.Label, from, to, timeChanged, roomChanged));
        }
        return new ChangeSummary(changes.Count(c => c.TimeChanged), changes.Count(c => c.RoomChanged), changes.Count, changes);
    }
}

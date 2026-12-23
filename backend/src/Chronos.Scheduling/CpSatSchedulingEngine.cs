using System.Diagnostics;
using Google.OrTools.Sat;

namespace Chronos.Scheduling;

/// <summary>
/// Constraint-programming engine on Google OR-Tools CP-SAT.
///
/// Exam timetabling. Decision variables: x[s,t,r] = 1 when exam s is sat in slot t and room r. Only combinations
/// that pass the unary checks (capacity, room type, availability, locks) are created, which keeps
/// the model small.
///
/// Hard constraints: each exam placed exactly once; at most one exam per room, invigilator and
/// section in each sitting (no student clash). Soft constraints (objective): two exams for one
/// section on the same day, invigilator daily overload, last-sitting exams, invigilator preferences. In repair mode
/// the objective also charges for every time change and room change against the baseline:
/// the Minimal Perturbation Problem.
/// </summary>
public sealed class CpSatSchedulingEngine : ISchedulingEngine
{
    public string Name => "CP-SAT";

    public ScheduleResult Solve(ScheduleProblem problem, SolveOptions options)
    {
        var watch = Stopwatch.StartNew();
        var diagnostics = InfeasibilityDiagnostics.Check(problem);
        if (diagnostics.Count > 0)
            return new ScheduleResult { Status = SolveStatus.Infeasible, Messages = diagnostics, Engine = Name, ElapsedMilliseconds = watch.ElapsedMilliseconds };

        var w = problem.Weights;
        var model = new CpModel();
        var slots = problem.Slots;
        var slotById = slots.ToDictionary(s => s.Id);
        var repair = options.MinimisePerturbation && problem.Baseline.Count > 0;

        // x[(sessionIdx, slotId, roomId)]
        var x = new Dictionary<(int S, int T, int R), BoolVar>();
        for (var si = 0; si < problem.Sessions.Count; si++)
        {
            var s = problem.Sessions[si];
            foreach (var (t, r) in Domain.AllowedPlacements(problem, s))
                x[(si, t, r)] = model.NewBoolVar($"x_{si}_{t}_{r}");
        }

        var bySession = x.GroupBy(kv => kv.Key.S).ToDictionary(g => g.Key, g => g.ToList());
        for (var si = 0; si < problem.Sessions.Count; si++)
            model.AddExactlyOne(bySession[si].Select(kv => (ILiteral)kv.Value));

        // Resource clashes: room, faculty, section.
        foreach (var g in x.GroupBy(kv => (kv.Key.T, kv.Key.R)))
            if (g.Count() > 1) model.AddAtMostOne(g.Select(kv => (ILiteral)kv.Value));
        foreach (var g in x.GroupBy(kv => (kv.Key.T, problem.Sessions[kv.Key.S].FacultyId)))
            if (g.Count() > 1) model.AddAtMostOne(g.Select(kv => (ILiteral)kv.Value));
        foreach (var g in x.GroupBy(kv => (kv.Key.T, problem.Sessions[kv.Key.S].SectionId)))
            if (g.Count() > 1) model.AddAtMostOne(g.Select(kv => (ILiteral)kv.Value));

        var objective = new List<LinearExpr>();

        // Soft (heavy): a section should sit at most one exam per day.
        foreach (var g in x.GroupBy(kv => (problem.Sessions[kv.Key.S].SectionId, slotById[kv.Key.T].Day)))
        {
            var count = g.Select(kv => kv.Key.S).Distinct().Count();
            if (count < 2) continue;
            var excess = model.NewIntVar(0, count, $"rep_{g.Key.SectionId}_{g.Key.Day}");
            model.Add(LinearExpr.Sum(g.Select(kv => kv.Value)) <= 1 + excess);
            objective.Add(excess * w.SameDayRepeat);
        }

        // Soft: faculty daily load.
        foreach (var g in x.GroupBy(kv => (problem.Sessions[kv.Key.S].FacultyId, slotById[kv.Key.T].Day)))
        {
            if (!problem.FacultyMaxPerDay.TryGetValue(g.Key.FacultyId, out var max)) continue;
            var count = g.Select(kv => kv.Key.S).Distinct().Count();
            if (count <= max) continue;
            var over = model.NewIntVar(0, count, $"load_{g.Key.FacultyId}_{g.Key.Day}");
            model.Add(LinearExpr.Sum(g.Select(kv => kv.Value)) <= max + over);
            objective.Add(over * w.FacultyOverload);
        }

        // Soft: last period of the day, and faculty preferences.
        foreach (var (key, v) in x)
        {
            var slot = slotById[key.T];
            var cost = 0;
            if (slot.Period == problem.LastPeriodOf(slot.Day)) cost += w.LatePeriod;
            cost -= problem.FacultyPreferences.GetValueOrDefault((problem.Sessions[key.S].FacultyId, key.T), 0) * w.Preference;
            if (cost != 0) objective.Add(v * cost);
        }

        // Minimal perturbation: charge for leaving the baseline slot or room.
        if (repair)
        {
            for (var si = 0; si < problem.Sessions.Count; si++)
            {
                var s = problem.Sessions[si];
                if (!problem.Baseline.TryGetValue(s.Key, out var b)) continue;
                var vars = bySession[si];
                var keepSlot = vars.Where(kv => kv.Key.T == b.SlotId).Select(kv => kv.Value).ToList();
                var keepRoom = vars.Where(kv => kv.Key.R == b.RoomId).Select(kv => kv.Value).ToList();
                // (1 - Σ keep) is 1 exactly when the session moves away.
                objective.Add(w.TimeChange - LinearExpr.Sum(keepSlot) * w.TimeChange);
                objective.Add(w.RoomChange - LinearExpr.Sum(keepRoom) * w.RoomChange);
            }
        }

        if (objective.Count > 0) model.Minimize(LinearExpr.Sum(objective));

        // Warm start: the greedy engine finds a valid timetable in milliseconds (keeping the
        // baseline where possible). Giving it to CP-SAT as a complete hint means the solver begins
        // from a feasible solution and only has to improve it, so a short time limit still returns
        // a usable result. If greedy fails, fall back to hinting the baseline.
        // Full regeneration must not be biased towards the old timetable, so its warm start is
        // built from scratch (only locked/completed sessions are kept).
        var warmProblem = repair ? problem : WithoutBaseline(problem);
        var warm = new GreedyRepairEngine().Solve(warmProblem, new SolveOptions());
        var start = warm.IsUsable ? warm.Assignment : repair ? problem.Baseline : null;
        if (start is not null)
            for (var si = 0; si < problem.Sessions.Count; si++)
            {
                start.TryGetValue(problem.Sessions[si].Key, out var p);
                foreach (var kv in bySession[si])
                    model.AddHint(kv.Value, p is not null && kv.Key.T == p.SlotId && kv.Key.R == p.RoomId ? 1 : 0);
            }

        var solver = new CpSolver
        {
            StringParameters = $"max_time_in_seconds:{options.TimeLimitSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)} num_workers:{options.Workers} random_seed:1 cp_model_presolve:false"
        };
        var status = solver.Solve(model);
        watch.Stop();

        var result = new ScheduleResult
        {
            Status = status switch
            {
                CpSolverStatus.Optimal => SolveStatus.Optimal,
                CpSolverStatus.Feasible => SolveStatus.Feasible,
                CpSolverStatus.Infeasible => SolveStatus.Infeasible,
                CpSolverStatus.ModelInvalid => SolveStatus.Invalid,
                _ => SolveStatus.Timeout
            },
            Engine = Name,
            ElapsedMilliseconds = watch.ElapsedMilliseconds
        };

        switch (result.Status)
        {
            case SolveStatus.Optimal or SolveStatus.Feasible:
                foreach (var (key, v) in x)
                    if (solver.BooleanValue(v))
                        result.Assignment[problem.Sessions[key.S].Key] = new Placement(key.T, key.R);
                result.Messages.Add(result.Status == SolveStatus.Optimal
                    ? $"Optimal schedule found in {watch.ElapsedMilliseconds} ms."
                    : $"Feasible schedule found; the time limit stopped the proof of optimality (gap {Gap(solver):P1}).");
                break;
            case SolveStatus.Infeasible:
                result.Messages.Add("No timetable satisfies all hard constraints. Free a room or slot, relax an unavailability, or unlock sessions.");
                break;
            case SolveStatus.Timeout:
                result.Messages.Add($"The solver found no feasible timetable within {options.TimeLimitSeconds:0.#} s. Nothing was published; try a longer time limit.");
                break;
            default:
                result.Messages.Add("The optimisation model was invalid.");
                break;
        }
        return result;
    }

    private static ScheduleProblem WithoutBaseline(ScheduleProblem p) => new()
    {
        Slots = p.Slots, Rooms = p.Rooms, Sessions = p.Sessions,
        FacultyUnavailable = p.FacultyUnavailable, RoomUnavailable = p.RoomUnavailable,
        FacultyPreferences = p.FacultyPreferences, FacultyMaxPerDay = p.FacultyMaxPerDay,
        Fixed = p.Fixed, Weights = p.Weights
    };

    private static double Gap(CpSolver solver)
    {
        var obj = solver.ObjectiveValue;
        var bound = solver.BestObjectiveBound;
        return Math.Abs(obj) < 1e-9 ? 0 : Math.Abs(obj - bound) / Math.Max(1, Math.Abs(obj));
    }
}

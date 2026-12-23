namespace Chronos.Scheduling;

public sealed record BenchmarkScenario(int Number, string Description);

public sealed record BenchmarkRun(
    int Scenario,
    string Strategy,
    string Status,
    bool Feasible,
    int TimeChanges,
    int RoomChanges,
    int SessionsMoved,
    double QualityPenalty,
    long Milliseconds);

public sealed record StrategySummary(
    string Strategy,
    int Runs,
    int FeasibleRuns,
    double AvgTimeChanges,
    double AvgRoomChanges,
    double AvgSessionsMoved,
    double AvgQualityPenalty,
    double AvgMilliseconds);

public sealed record BenchmarkReport(
    int Seed,
    double BaseQualityPenalty,
    IReadOnlyList<BenchmarkScenario> Scenarios,
    IReadOnlyList<BenchmarkRun> Runs,
    IReadOnlyList<StrategySummary> Summary);

/// <summary>
/// Experimental evaluation: applies random but reproducible disruptions to a feasible timetable
/// and compares minimal-perturbation repair, greedy rescheduling and full regeneration on
/// feasibility, number of changes, schedule quality and run time.
/// </summary>
public sealed class BenchmarkRunner(CpSatSchedulingEngine cpSat, GreedyRepairEngine greedy)
{
    public BenchmarkReport Run(ScheduleProblem baseProblem, IReadOnlyDictionary<string, Placement> baseAssignment,
        int scenarioCount, int seed, double timeLimitSeconds)
    {
        var random = new Random(seed);
        var scenarios = new List<BenchmarkScenario>();
        var runs = new List<BenchmarkRun>();
        var days = baseProblem.Days.ToList();
        var faculty = baseProblem.Sessions.Select(s => s.FacultyId).Distinct().OrderBy(f => f).ToList();
        var rooms = baseProblem.Rooms;

        for (var n = 1; n <= scenarioCount; n++)
        {
            var problem = Clone(baseProblem, baseAssignment);
            var parts = new List<string>();
            var kind = random.Next(3);
            if (kind is 0 or 2)
            {
                var f = faculty[random.Next(faculty.Count)];
                var day = days[random.Next(days.Count)];
                foreach (var t in problem.Slots.Where(s => s.Day == day)) problem.FacultyUnavailable.Add((f, t.Id));
                parts.Add($"faculty #{f} absent on day {day}");
            }
            if (kind is 1 or 2)
            {
                var r = rooms[random.Next(rooms.Count)];
                var day = days[random.Next(days.Count)];
                foreach (var t in problem.Slots.Where(s => s.Day == day)) problem.RoomUnavailable.Add((r.Id, t.Id));
                parts.Add($"room {r.Code} closed on day {day}");
            }
            scenarios.Add(new BenchmarkScenario(n, string.Join(" + ", parts)));

            runs.Add(Measure(n, "MinimalPerturbation", problem, baseAssignment,
                () => cpSat.Solve(problem, new SolveOptions { MinimisePerturbation = true, TimeLimitSeconds = timeLimitSeconds })));
            runs.Add(Measure(n, "Greedy", problem, baseAssignment, () => greedy.Solve(problem, new SolveOptions())));
            runs.Add(Measure(n, "FullRegeneration", problem, baseAssignment,
                () => cpSat.Solve(problem, new SolveOptions { MinimisePerturbation = false, TimeLimitSeconds = timeLimitSeconds })));
        }

        var summary = runs.GroupBy(r => r.Strategy).Select(g =>
        {
            var ok = g.Where(r => r.Feasible).ToList();
            double Avg(Func<BenchmarkRun, double> f) => ok.Count == 0 ? 0 : Math.Round(ok.Average(f), 2);
            return new StrategySummary(g.Key, g.Count(), ok.Count,
                Avg(r => r.TimeChanges), Avg(r => r.RoomChanges), Avg(r => r.SessionsMoved),
                Avg(r => r.QualityPenalty), Math.Round(g.Average(r => (double)r.Milliseconds), 1));
        }).ToList();

        return new BenchmarkReport(seed, QualityEvaluator.Evaluate(baseProblem, baseAssignment).Total, scenarios, runs, summary);
    }

    private static BenchmarkRun Measure(int scenario, string strategy, ScheduleProblem problem,
        IReadOnlyDictionary<string, Placement> baseAssignment, Func<ScheduleResult> solve)
    {
        var result = solve();
        if (!result.IsUsable)
            return new BenchmarkRun(scenario, strategy, result.Status.ToString(), false, 0, 0, 0, 0, result.ElapsedMilliseconds);
        var feasible = ScheduleValidator.HardCount(ScheduleValidator.Validate(problem, result.Assignment)) == 0;
        var changes = ChangeAnalyzer.Compare(problem.Sessions, baseAssignment, result.Assignment);
        return new BenchmarkRun(scenario, strategy, result.Status.ToString(), feasible, changes.TimeChanges, changes.RoomChanges,
            changes.SessionsMoved, QualityEvaluator.Evaluate(problem, result.Assignment).Total, result.ElapsedMilliseconds);
    }

    private static ScheduleProblem Clone(ScheduleProblem p, IReadOnlyDictionary<string, Placement> baseline) => new()
    {
        Slots = p.Slots,
        Rooms = p.Rooms,
        Sessions = p.Sessions,
        FacultyUnavailable = [.. p.FacultyUnavailable],
        RoomUnavailable = [.. p.RoomUnavailable],
        FacultyPreferences = p.FacultyPreferences,
        FacultyMaxPerDay = p.FacultyMaxPerDay,
        Fixed = new Dictionary<string, FixedPlacement>(p.Fixed),
        Baseline = baseline.ToDictionary(kv => kv.Key, kv => kv.Value),
        Weights = p.Weights
    };
}

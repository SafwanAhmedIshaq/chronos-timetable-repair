using Chronos.Domain;
using Chronos.Infrastructure.Data;
using Chronos.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace Chronos.Infrastructure.Services;

public sealed record RepairBatch(Guid BatchId, int BaseTimetableId, int BaseVersion, int BaseHardConflicts, IReadOnlyList<string> BaseConflictMessages, IReadOnlyList<RepairProposal> Proposals);

public sealed record ProposalDetail(RepairProposal Proposal, IReadOnlyList<SessionChange> Changes);

/// <summary>
/// Disruption-aware repair. For the published timetable and the active disruptions it computes up
/// to three alternatives — minimal-perturbation CP-SAT, greedy rescheduling, and full regeneration —
/// stores each as a draft version, and lets an administrator approve one.
/// </summary>
public class RepairService(
    ChronosDbContext db,
    ProblemBuilder builder,
    CpSatSchedulingEngine cpSat,
    GreedyRepairEngine greedy,
    TimetableService timetables,
    AuditService audit,
    NotificationService notifications,
    ICurrentUser user)
{
    public async Task<RepairBatch> FindRepairsAsync(int? week, double timeLimitSeconds, IReadOnlyCollection<RepairStrategy>? strategies = null)
    {
        var published = await timetables.GetPublishedAsync()
                        ?? throw AppException.Conflict("There is no published timetable to repair. Generate and publish one first.");
        strategies ??= [RepairStrategy.MinimalPerturbation, RepairStrategy.Greedy, RepairStrategy.FullRegeneration];

        var problem = await builder.BuildAsync(published, includeDisruptions: true, week: week);
        var baseAssignment = ProblemBuilder.ToAssignment(published.Sessions);
        var baseConflicts = ScheduleValidator.Validate(problem, baseAssignment);
        var baseQuality = QualityEvaluator.Evaluate(problem, baseAssignment).Total;
        var flags = published.Sessions.ToDictionary(s => SessionRequest.MakeKey(s.OfferingId, s.SessionIndex));
        var batchId = Guid.NewGuid();
        var proposals = new List<RepairProposal>();

        foreach (var strategy in strategies.Distinct())
        {
            var result = strategy switch
            {
                RepairStrategy.MinimalPerturbation => cpSat.Solve(problem, new SolveOptions { MinimisePerturbation = true, TimeLimitSeconds = timeLimitSeconds }),
                RepairStrategy.Greedy => greedy.Solve(problem, new SolveOptions()),
                _ => cpSat.Solve(problem, new SolveOptions { MinimisePerturbation = false, TimeLimitSeconds = timeLimitSeconds })
            };

            var proposal = new RepairProposal
            {
                BatchId = batchId,
                BaseTimetableId = published.Id,
                Strategy = strategy,
                SolverStatus = result.Status.ToString(),
                SolveMilliseconds = result.ElapsedMilliseconds,
                BaseQualityPenalty = baseQuality,
                Week = week,
                CreatedBy = user.Username,
                Message = string.Join(" ", result.Messages)
            };

            if (result.IsUsable)
            {
                var conflicts = ScheduleValidator.Validate(problem, result.Assignment);
                var changes = ChangeAnalyzer.Compare(problem.Sessions, baseAssignment, result.Assignment);
                proposal.RemainingConflicts = ScheduleValidator.HardCount(conflicts);
                proposal.Feasible = proposal.RemainingConflicts == 0;
                proposal.TimeChanges = changes.TimeChanges;
                proposal.RoomChanges = changes.RoomChanges;
                proposal.SessionsMoved = changes.SessionsMoved;
                proposal.QualityPenalty = QualityEvaluator.Evaluate(problem, result.Assignment).Total;

                var version = await timetables.NextVersionAsync();
                var draft = new Timetable
                {
                    Name = $"Repair ({Describe(strategy)}) of v{published.VersionNumber}",
                    VersionNumber = version,
                    ParentId = published.Id,
                    Origin = $"Repair: {strategy}",
                    EffectiveFromWeek = week,
                    CreatedBy = user.Username,
                    QualityPenalty = proposal.QualityPenalty,
                    Notes = proposal.Message,
                    Sessions = TimetableService.ToSessions(result.Assignment, flags)
                };
                db.Timetables.Add(draft);
                await db.SaveChangesAsync();
                proposal.ProposedTimetableId = draft.Id;
            }
            else
            {
                proposal.Status = ProposalStatus.Failed;
                proposal.Feasible = false;
            }
            proposals.Add(proposal);
            db.RepairProposals.Add(proposal);
        }

        audit.Record("FindRepairs", nameof(RepairProposal), null,
            $"Batch {batchId} on v{published.VersionNumber}: {ScheduleValidator.HardCount(baseConflicts)} conflict(s); " +
            string.Join("; ", proposals.Select(p => $"{p.Strategy}={p.SolverStatus}, moved {p.SessionsMoved}")));
        await db.SaveChangesAsync();

        return new RepairBatch(batchId, published.Id, published.VersionNumber, ScheduleValidator.HardCount(baseConflicts),
            baseConflicts.Where(c => c.Severity == ConflictSeverity.Hard).Select(c => c.Message).ToList(), proposals);
    }

    public async Task<RepairBatch> GetBatchAsync(Guid batchId)
    {
        var proposals = await db.RepairProposals.AsNoTracking().Where(p => p.BatchId == batchId).OrderBy(p => p.Strategy).ToListAsync();
        if (proposals.Count == 0) throw AppException.NotFound("Repair batch");
        var baseTimetable = await timetables.GetAsync(proposals[0].BaseTimetableId);
        var problem = await builder.BuildAsync(baseTimetable, week: proposals[0].Week);
        var conflicts = ScheduleValidator.Validate(problem, ProblemBuilder.ToAssignment(baseTimetable.Sessions));
        return new RepairBatch(batchId, baseTimetable.Id, baseTimetable.VersionNumber, ScheduleValidator.HardCount(conflicts),
            conflicts.Where(c => c.Severity == ConflictSeverity.Hard).Select(c => c.Message).ToList(), proposals);
    }

    public async Task<List<RepairBatch>> ListBatchesAsync(int take = 20)
    {
        var ids = await db.RepairProposals.AsNoTracking()
            .GroupBy(p => p.BatchId)
            .Select(g => new { g.Key, At = g.Max(p => p.CreatedAt) })
            .OrderByDescending(x => x.At).Take(take).Select(x => x.Key).ToListAsync();
        var all = await db.RepairProposals.AsNoTracking().Where(p => ids.Contains(p.BatchId)).ToListAsync();
        var versions = await db.Timetables.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.VersionNumber);
        return ids.Select(id =>
        {
            var ps = all.Where(p => p.BatchId == id).OrderBy(p => p.Strategy).ToList();
            return new RepairBatch(id, ps[0].BaseTimetableId, versions.GetValueOrDefault(ps[0].BaseTimetableId), -1, [], ps);
        }).ToList();
    }

    public async Task<ProposalDetail> GetProposalAsync(int id)
    {
        var proposal = await db.RepairProposals.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id) ?? throw AppException.NotFound("Repair proposal");
        if (proposal.ProposedTimetableId is null) return new ProposalDetail(proposal, []);
        var before = await timetables.GetAsync(proposal.BaseTimetableId);
        var after = await timetables.GetAsync(proposal.ProposedTimetableId.Value);
        var problem = await builder.BuildAsync(before);
        var changes = ChangeAnalyzer.Compare(problem.Sessions, ProblemBuilder.ToAssignment(before.Sessions), ProblemBuilder.ToAssignment(after.Sessions));
        return new ProposalDetail(proposal, changes.Changes);
    }

    public async Task<PublishResult> ApproveAsync(int id)
    {
        var proposal = await db.RepairProposals.FirstOrDefaultAsync(p => p.Id == id) ?? throw AppException.NotFound("Repair proposal");
        if (proposal.Status != ProposalStatus.Pending)
            throw AppException.Conflict($"This proposal is already {proposal.Status}.");
        if (!proposal.Feasible || proposal.ProposedTimetableId is null)
            throw AppException.Conflict("An infeasible proposal cannot be approved.");
        var published = await db.Timetables.FirstOrDefaultAsync(t => t.Status == TimetableStatus.Published);
        if (published?.Id != proposal.BaseTimetableId)
            throw AppException.Conflict("The published timetable changed after this repair was computed. Find repairs again.");

        var result = await timetables.PublishAsync(proposal.ProposedTimetableId.Value);
        if (!result.Published)
            throw AppException.Conflict("The repaired timetable no longer passes validation (constraints changed). Find repairs again.",
                result.Conflicts.Select(c => c.Message));

        proposal.Status = ProposalStatus.Approved;
        proposal.DecidedAt = DateTime.UtcNow;
        proposal.DecidedBy = user.Username;
        await RejectSiblingsAsync(proposal);
        audit.Record("ApproveRepair", nameof(RepairProposal), proposal.Id,
            $"{proposal.Strategy} approved: {proposal.TimeChanges} time change(s), {proposal.RoomChanges} room change(s).");
        await db.SaveChangesAsync();
        return result;
    }

    public async Task RejectAsync(int id)
    {
        var proposal = await db.RepairProposals.FirstOrDefaultAsync(p => p.Id == id) ?? throw AppException.NotFound("Repair proposal");
        if (proposal.Status != ProposalStatus.Pending)
            throw AppException.Conflict($"This proposal is already {proposal.Status}.");
        await MarkRejectedAsync(proposal);
        audit.Record("RejectRepair", nameof(RepairProposal), proposal.Id, $"{proposal.Strategy} rejected.");
        await db.SaveChangesAsync();
    }

    private async Task RejectSiblingsAsync(RepairProposal approved)
    {
        var siblings = await db.RepairProposals.Where(p => p.BatchId == approved.BatchId && p.Id != approved.Id && p.Status == ProposalStatus.Pending).ToListAsync();
        foreach (var s in siblings) await MarkRejectedAsync(s);
    }

    private async Task MarkRejectedAsync(RepairProposal proposal)
    {
        proposal.Status = ProposalStatus.Rejected;
        proposal.DecidedAt = DateTime.UtcNow;
        proposal.DecidedBy = user.Username;
        if (proposal.ProposedTimetableId is int tid && await db.Timetables.FindAsync(tid) is { Status: TimetableStatus.Draft } draft)
            draft.Status = TimetableStatus.Rejected;
    }

    public static string Describe(RepairStrategy s) => s switch
    {
        RepairStrategy.MinimalPerturbation => "minimal perturbation",
        RepairStrategy.Greedy => "greedy",
        _ => "full regeneration"
    };
}

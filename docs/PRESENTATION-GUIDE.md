# Chronos — Presentation Guide

A plain-language explanation of how Chronos works, a demo script, and likely viva questions.

---

## 1. The problem in one minute

A university publishes a weekly timetable. Then something changes: a teacher is on leave Monday,
a lab's AC breaks on Thursday. Some classes are now impossible.

- **Fixing by hand** often creates new clashes.
- **Regenerating from scratch** produces a valid timetable but moves almost every class, which
  confuses students and staff.

Chronos repairs the timetable so it is valid again **and** as close as possible to the original.
In research this is called the **Minimal Perturbation Problem** (Müller et al., 2005).

## 2. Architecture (layers)

```
Angular UI  ──HTTP/JSON + JWT──►  ASP.NET Core Web API (controllers, auth)
                                        │
                              Application services (TimetableService, RepairService)
                                        │                        │
                         EF Core + SQL Server / SQLite     Scheduling core (no database)
                                                           ├─ CP-SAT engine
                                                           ├─ Greedy engine
                                                           ├─ Validator
                                                           └─ Metrics / Benchmark
```

Key design decisions worth mentioning:

1. **The scheduling core knows nothing about the database.** `ProblemBuilder` converts DB rows into
   a plain `ScheduleProblem`. This makes the solver unit-testable and swappable.
2. **Solver adapter (`ISchedulingEngine`).** CP-SAT and Greedy implement the same interface, so the
   benchmark can compare them fairly (Strategy / Adapter pattern).
3. **Independent validation.** `ScheduleValidator` re-checks every solver result and every manual
   edit without using the solver. Nothing is published unless it reports zero hard conflicts.
4. **Versions, never overwrites.** Every generate / edit / repair / rollback creates a new
   `Timetable` version linked to its parent. Only one is `Published` at a time.

## 3. How the CP-SAT model works

**Decision variable:** `x[s, t, r] = 1` if session *s* is held in time slot *t* in room *r*.
Variables are created only for combinations that are possible on their own (the room is big enough
and of the right type, the teacher is available, the room is open). That alone removes most of the
search space.

**Hard constraints (must hold):**

| Constraint | Model |
|---|---|
| Every session placed exactly once | `ExactlyOne(x[s,*,*])` |
| No room double-booking | `AtMostOne(x[*,t,r])` for each slot and room |
| No teacher teaching two classes at once | `AtMostOne` over the teacher's sessions in slot *t* |
| No section attending two classes at once | `AtMostOne` over the section's sessions in slot *t* |
| Capacity, room type, availability, locks | variable not created at all |

**Soft constraints (penalties to minimise):** two meetings of the same course on one day (8),
teacher over their daily limit (5), last-period classes (1), teacher slot preferences (±weight).

**Repair mode adds:** +10 for every session whose **time** changes, +4 for every **room** change,
compared with the published timetable. The solver also starts its search from the current timetable
(a "hint"). Result: it moves only what it must.

**Three strategies compared:**

| Strategy | Idea | Typical result |
|---|---|---|
| Minimal perturbation (CP-SAT) | quality + change penalties | fewest moves, always valid if possible |
| Greedy rescheduling | keep valid sessions, move broken ones to the first free slot | very fast, but can fail or give lower quality |
| Full regeneration (CP-SAT) | solve again ignoring the old timetable | valid, but moves almost everything |

## 4. Approval workflow

1. Coordinator records a disruption → the system shows how many published sessions it hits.
2. **Find repairs** → each strategy produces a *draft* version and a *proposal* with metrics.
3. The comparison page highlights the least disruptive feasible option and lists every moved class.
4. An **Admin** approves one. The system re-validates it and checks that the published timetable
   has not changed since (stale-proposal check). It then publishes the draft, archives the old
   version, rejects the sibling proposals, notifies affected faculty and students, and writes an
   audit entry.
5. **Rollback:** any earlier version can be restored. It is copied into a new version and
   published only if it is still valid under current constraints.

Infeasible or timed-out results are stored as `Failed` proposals and can never be approved.

## 5. Demo script (about 7 minutes)

1. **Login as `admin`.** Dashboard: 72 sessions, 0 conflicts, published v1.
2. **Timetable → By section → BSE-5B.** Point out the colour-coded week grid. Switch to *By faculty*
   and *By room*.
3. **Manual edit + conflict detection:** choose an older version → *Make editable draft* → click a
   class → move it onto a slot where that section already has a class. The panel warns *"A section
   has two classes at once"* **before** saving.
4. **Disruptions:** record *Faculty absence — Engr. Muhammad Nauman — Monday*, and
   *Room closure — LAB-1 — Thursday*. Note "sessions hit".
5. **Find repairs** (all three strategies). On the comparison table:
   - Minimal perturbation: ~3 sessions moved
   - Greedy: similar moves, sometimes lower quality or a failure
   - Full regeneration: ~70 sessions moved
6. Open the MPP proposal: the *From → To* list and the grid with moved classes in amber.
   **Approve & publish.**
7. **Login as `nauman`** (faculty) → Notifications shows "your timetable changed".
   My Timetable shows only his classes.
8. **Versions:** compare v1 and the new version (only the moved sessions differ). Show *Roll back*.
9. **Benchmark:** run 8 scenarios. Summary cards show average moves per strategy (the evaluation
   from proposal §3.2, step 5).
10. **Audit trail:** every action with user and time.

## 6. Software construction practices shown

- Layered / clean architecture with dependency injection
- SOLID: single-responsibility services, `ISchedulingEngine` abstraction (open/closed, dependency inversion)
- Defensive programming: server-side validation, `AppException` → RFC 7807 problem responses
- Security: PBKDF2 password hashing with salt, JWT, role-based `[Authorize]`, audit trail
- Testing: 14 xUnit tests (unit + in-memory API integration with `WebApplicationFactory`)
- Configuration: SQLite for development, SQL Server in Docker, selected by `Database:Provider`
- Docker Compose for reproducible deployment

## 7. Likely viva questions

**Why CP-SAT and not a genetic algorithm?** CP-SAT proves feasibility and optimality, handles hard
constraints exactly, and reports infeasibility instead of returning a near-valid schedule.

**What if no solution exists?** Pre-checks (`InfeasibilityDiagnostics`) explain obvious causes, for
example "LAB sessions need 16 room-slots but only 10 are open". Otherwise the solver reports
`Infeasible` or `Timeout` and nothing is published.

**How do you guarantee the solver output is correct?** `ScheduleValidator` re-checks every result
independently. Publishing is blocked if it finds any hard conflict.

**What is a locked or completed session?** Locked: an admin pinned it, so the solver may not move
it. Completed: it already happened this week, so later disruptions do not apply to it.

**How is "minimal disruption" measured?** Number of sessions whose time slot changed, and whose room
changed, versus the published version (`ChangeAnalyzer`).

**Scalability?** One department: 72 sessions × 30 slots × 11 rooms ≈ 13k variables, solved
optimally in seconds. The time limit is configurable. Larger instances still return the best
feasible solution found within the limit.

**Limitations (from proposal §4):** one department, predefined sections, weekly timetable, no ERP
integration, no individual student enrolment.

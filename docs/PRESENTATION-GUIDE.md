# Chronos — Presentation Guide

> Step-by-step test cases with expected results: see `DEMO-TEST-WORKFLOW.md` (and Chronos-Demo-Test-Workflow.pdf).

A plain-language explanation of how Chronos works, a demo script, and likely viva questions.

---

## 1. The problem in one minute

A university publishes a final-exam timetable (date sheet). Every paper has a day, a sitting and a
room, no student group has two papers at once, and ideally only one paper a day. Then something
changes: an invigilator is ill on Wednesday, a hall is booked for an event. Some exams are now impossible.

- **Fixing by hand** often creates new clashes (two papers for one section, a double-booked room).
- **Regenerating from scratch** produces a valid date sheet but moves almost every paper, which
  confuses students who already planned their preparation.

Chronos generates a clash-free exam timetable and repairs it so it is valid again **and** as close
as possible to the published one.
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

**Decision variable:** `x[s, t, r] = 1` if exam *s* is sat in sitting *t* in room *r*.
The sample exam week is Monday–Saturday with three 2-hour sittings a day (18 sittings), 40 papers.
Variables are created only for combinations that are possible on their own (the room is big enough
and a lab for practical exams, the invigilator is available, the room is open). That alone removes most of the
search space.

**Hard constraints (must hold):**

| Constraint | Model |
|---|---|
| Every exam placed exactly once | `ExactlyOne(x[s,*,*])` |
| No room double-booking | `AtMostOne(x[*,t,r])` for each slot and room |
| No invigilator in two rooms at once | `AtMostOne` over the invigilator's exams in sitting *t* |
| **No student clash**: a section never sits two exams at once | `AtMostOne` over the section's exams in sitting *t* |
| Capacity, room type, availability, locks | variable not created at all |

**Soft constraints (penalties to minimise):** a section sitting two exams on the same day (20),
invigilator over their daily limit (5), exams in the last sitting (1), invigilator preferences (±weight).

**Repair mode adds:** +10 for every exam whose **sitting** changes, +4 for every **room** change,
compared with the published timetable. The solver also starts its search from the current timetable
(a "hint"). Result: it moves only what it must.

**Three strategies compared:**

| Strategy | Idea | Typical result |
|---|---|---|
| Minimal perturbation (CP-SAT) | quality + change penalties | fewest moves, always valid if possible |
| Greedy rescheduling | keep valid exams, move broken ones to the first free slot | very fast, but can fail or give lower quality |
| Full regeneration (CP-SAT) | solve again ignoring the old timetable | valid, but moves almost everything |

## 4. Approval workflow

1. Coordinator records a disruption → the system shows how many published exams it hits.
2. **Find repairs** → each strategy produces a *draft* version and a *proposal* with metrics.
3. The comparison page highlights the least disruptive feasible option and lists every moved exam.
4. An **Admin** approves one. The system re-validates it and checks that the published timetable
   has not changed since (stale-proposal check). It then publishes the draft, archives the old
   version, rejects the sibling proposals, notifies affected invigilators and students, and writes an
   audit entry.
5. **Rollback:** any earlier version can be restored. It is copied into a new version and
   published only if it is still valid under current constraints.

Infeasible or timed-out results are stored as `Failed` proposals and can never be approved.

## 5. Demo script (about 7 minutes)

1. **Run RESET-DEMO.bat, then login as `admin`.** Dashboard: 40 scheduled exams, 0 conflicts, published v1.
2. **Exam Timetable → By section → BSE-5B.** Point out: 5 papers, **one per day**, the practical
   (SEL-311, Thursday) in LAB-1. Switch to *By invigilator* and *By room*.
3. **Manual edit + clash detection:** *Make editable draft* → click an exam → move it onto a sitting
   where that section already has a paper. The panel warns *"A section has two exams at the same
   time (student clash)"* **before** saving.
4. **Disruptions:** record *Invigilator absence — Engr. Muhammad Nauman — Thursday of the exam week (e.g. 31 Dec)*, and
   *Room closure — R-201 — Wednesday (e.g. 30 Dec)*. First show that **yesterday's date is rejected**
   ("The date cannot be in the past") — checked in the browser and again on the server. Note "exams hit".
5. **Find repairs** (all three strategies). On the comparison table:
   - Minimal perturbation: only the 3 affected exams move
   - Greedy: similar moves, sometimes lower quality or a failure
   - Full regeneration: 39–40 of 40 exams move
6. Open the MPP proposal: the *From → To* list and the grid with moved exams in amber.
   **Approve & publish.**
7. **Login as `nauman`** (invigilator) → Notifications shows "your exam schedule changed".
   My Exams shows only his papers. **Login as `student`** → the section's exam timetable.
8. **Versions:** compare v1 and the new version (only the moved exams differ). Show *Roll back*.
9. **Benchmark:** run 8 scenarios. Summary cards show average moves per strategy (the evaluation
   from proposal §3.2, step 5).
10. **Audit trail:** every action with user and time.

## 6. Software construction practices shown

- Layered / clean architecture with dependency injection
- SOLID: single-responsibility services, `ISchedulingEngine` abstraction (open/closed, dependency inversion)
- Defensive programming: server-side validation, `AppException` → RFC 7807 problem responses
- Security: PBKDF2 password hashing with salt, JWT, role-based `[Authorize]`, audit trail
- Testing: 17 xUnit tests (unit + in-memory API integration with `WebApplicationFactory`)
- Configuration: SQLite for development, SQL Server in Docker, selected by `Database:Provider`
- Docker Compose for reproducible deployment

## 7. Likely viva questions

**Why CP-SAT and not a genetic algorithm?** CP-SAT proves feasibility and optimality, handles hard
constraints exactly, and reports infeasibility instead of returning a near-valid schedule.

**What if no solution exists?** Pre-checks (`InfeasibilityDiagnostics`) explain obvious causes, for
example "a section needs 7 exams but the exam week has only 6 sittings" or "Lab exams need more lab room-slots than are open". Otherwise the solver reports
`Infeasible` or `Timeout` and nothing is published.

**How do you guarantee the solver output is correct?** `ScheduleValidator` re-checks every result
independently. Publishing is blocked if it finds any hard conflict.

**Where are dates validated?** The exam week has real dates (next Monday–Saturday, from `ExamCalendar`). A disruption date must not be in the past, not a Sunday, and inside the exam week. The browser checks it for convenience; the server (`DisruptionsController` + `ExamCalendar.Resolve`) checks it again, because the browser can be bypassed.

**What is a locked or completed exam?** Locked: an admin pinned it, so the solver may not move
it. Completed: it has already been sat, so later disruptions do not apply to it.

**How is "minimal disruption" measured?** Number of exams whose sitting changed, and whose room
changed, versus the published version (`ChangeAnalyzer`).

**Scalability?** One department: 40 exams × 18 sittings × 11 rooms ≈ 5k variables, solved
optimally in under a second. The time limit is configurable. Larger instances still return the best
feasible solution found within the limit.

**Limitations (from proposal §4):** one department, predefined sections, one paper per course and
section, course teachers invigilate, no ERP integration, no individual student registrations.

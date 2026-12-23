# Chronos — Examination Scheduling & Timetable Repair

SEN-311 Software Construction · BSE 5(B) · Bahria University Karachi Campus

Chronos generates clash-free university **examination timetables** with constraint programming (Google
OR-Tools CP-SAT): no section sits two papers at once, at most one paper per day where possible,
practicals in labs, room capacity and invigilator availability respected. It **repairs** a published exam
timetable after a disruption (invigilator absence, room closure, blocked sitting) while moving as few
exams as possible — the *Minimal Perturbation Problem*.
Administrators compare alternative repairs and approve one before it is published.

## Run it locally (no Docker, no SQL Server needed)

Requirements: .NET 10 SDK, Node.js 20+.

```bash
# 1. API (uses a local SQLite file; seeds a sample department and publishes a first exam timetable, ~10 s)
cd backend/src/Chronos.Api
dotnet run --urls http://localhost:5080

# 2. Web app (second terminal)
cd frontend
npm install        # first time only
npx ng serve       # open http://localhost:4200
```

Demo accounts — password **`Chronos@123`**:

| Username | Role | Can do |
|---|---|---|
| `admin` | Admin | everything, including approving repairs and rollback |
| `coordinator` | Coordinator | manage resources, timetables, disruptions; review/reject repairs |
| `nauman` | Faculty | view own exams and notifications |
| `student` | Student (BSE-5B) | view section exam timetable and notifications |

## Run with Docker Compose (SQL Server)

```bash
docker compose up --build      # open http://localhost:8080
```

## Run the tests

```bash
cd backend
dotnet test          # 14 tests: validator, CP-SAT, greedy, security, API integration
```

## Project structure

```
backend/
  src/Chronos.Domain          Entities: rooms, slots, faculty, sections, courses, offerings,
                              timetables (versions), sessions, disruptions, proposals, users, audit
  src/Chronos.Scheduling      Solver-independent core (no database):
      Model.cs                  ScheduleProblem, ISchedulingEngine (solver adapter port)
      CpSatSchedulingEngine.cs  CP-SAT model for generation and minimal-perturbation repair
      GreedyRepairEngine.cs     Greedy baseline
      ScheduleValidator.cs      Independent hard/soft constraint checker
      Metrics.cs                Quality score and change analysis
      BenchmarkRunner.cs        Experimental comparison of the three strategies
  src/Chronos.Infrastructure  EF Core (SQL Server / SQLite), seed data, application services
      Services/TimetableService.cs   generate, edit, validate, publish, rollback
      Services/RepairService.cs      find repairs, approve, reject
  src/Chronos.Api             ASP.NET Core Web API, JWT auth, role-based authorization
  tests/Chronos.Tests         xUnit unit + integration tests
frontend/                     Angular 20 (standalone components, signals)
docs/PRESENTATION-GUIDE.md    How everything works, demo script, viva Q&A
docker-compose.yml
```

## Feature checklist (from the proposal, §3.1)

| Requirement | Where |
|---|---|
| Manage courses, faculty, sections, rooms, time slots | Academic Resources page · `ResourceControllers.cs` |
| Generate exam timetables with hard constraints and weighted preferences | Exam Timetable → Generate · `CpSatSchedulingEngine.cs` |
| Detect room, faculty and student conflicts, including manual edits | Conflicts panel, move dry-run · `ScheduleValidator.cs` |
| Record disruptions, preserve locked or completed exams | Disruptions page, lock/completed flags · `FixedPlacement` |
| Recommend feasible repairs and compare their impact | Repair Proposals page · `RepairService.cs` |
| Report infeasibility or timeouts without publishing invalid schedules | `InfeasibilityDiagnostics`, `PublishAsync` validation gate |
| Approve changes, timetable versions, rollback | Versions & Publishing page · `TimetableService.cs` |
| Role-based access and change notifications | JWT roles, `NotificationService` |
| Compare repair against greedy and full regeneration (§3.2 step 5) | Benchmark page · `BenchmarkRunner.cs` |

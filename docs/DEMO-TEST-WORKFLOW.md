# Chronos — Demo & Test Workflow

This is the live test workflow for presenting Chronos. Each test case says who signs in, what to click, and what the audience should see. Tick the box when it passes. The whole run takes about 13 minutes.

## Before you start

- Double-click **START-CHRONOS.bat** (or keep the app running) and open **http://localhost:4200**.
- For a clean start, double-click **RESET-DEMO.bat** first. It restores a fresh exam week; wait 20 seconds and refresh the browser.
- All passwords are **Chronos@123**. On the login page, the small buttons (admin, coordinator, nauman, student) fill in the login for you.
- The starting exam timetable is always the same after a reset, so the days, rooms and numbers below will match what you see. The exam week is the next Monday–Saturday (shown under each day in the timetable; e.g. Mon 28 Dec – Sat 2 Jan when presenting before 28 Dec).

## A. Sign-in and roles

| ID | Test | Sign in as | Steps | Expected result | Pass |
|---|---|---|---|---|---|
| TC-01 | Invalid login is rejected | — | Type admin with password wrong123 and click Sign in. | A red error: “Incorrect username or password.” Nobody is signed in. | ☐ |
| TC-02 | Admin dashboard | admin | Click the admin button, then Sign in. | Dashboard shows 40 scheduled exams, 40 exam papers, 0 hard conflicts and the published version “Fall 2026 – Final exam timetable”. | ☐ |
| TC-03 | Role-based menus | coordinator | Sign out, sign in as coordinator. Look at the left menu. | No Users page (admin only). Everything else for scheduling is there. | ☐ |

## B. Exam timetable generation (no clashes)

| ID | Test | Sign in as | Steps | Expected result | Pass |
|---|---|---|---|---|---|
| TC-04 | Section view: one paper per day | admin | Open Exam Timetable → By section → BSE-5B. | 5 papers on 5 different days: Mon CSC-320, Tue SEN-320, Wed SEN-311, Thu SEL-311 (practical, in LAB-1), Sat SEN-330. Top right: 0 hard conflicts, 0 warnings. | ☐ |
| TC-05 | Invigilator and room views | admin | Click By invigilator and pick Engr. Muhammad Nauman. Then click By room and pick LAB-2. | Nauman never has two exams in the same sitting. LAB-2 holds at most one exam per sitting. | ☐ |
| TC-06 | Generate a new exam timetable with CP-SAT | admin | Click Generate new… → Generate. | A new draft version appears in seconds with status Optimal or Feasible and 0 hard conflicts. It is NOT published until someone clicks Publish. | ☐ |

## C. Resources and input validation

| ID | Test | Sign in as | Steps | Expected result | Pass |
|---|---|---|---|---|---|
| TC-07 | Invalid input is rejected | admin | Academic Resources → Rooms → New. Code R-999, name Test room, capacity 0 → Save. | Error: “Capacity must be between 1 and 1000.” Nothing is saved. | ☐ |
| TC-08 | Add, edit and delete a record | admin | Same form, capacity 40 → Save. Click the new row, change the name → Save. Click Delete → confirm. | The room appears, the change is saved, then it disappears again. (Every step is written to the Audit Trail.) | ☐ |
| TC-09 | Invigilator availability | admin | Academic Resources → Faculty → click Dr. Kamran Ahmed. | The grid shows Friday blocked (X): the solver never gives him a Friday exam. | ☐ |

## D. Clash detection on a manual edit

| ID | Test | Sign in as | Steps | Expected result | Pass |
|---|---|---|---|---|---|
| TC-10 | Student clash is caught before saving | admin | 1. Exam Timetable → Make editable draft. 2. By section → BSE-5B → click SEN-320 (Tuesday, Sitting 1). 3. In Move to sitting choose Mon S1 (where CSC-320 already is). | The panel warns “A section has two exams at the same time (student clash)” before anything is saved. Do not save; this proves clashes are detected. | ☐ |

## E. Disruption → repair → approval (main feature)

| ID | Test | Sign in as | Steps | Expected result | Pass |
|---|---|---|---|---|---|
| TC-11 | A past date is rejected | admin | 1. Disruptions → When: One day → in Date type yesterday's date. 2. Click Record disruption. | The date box turns red and says “The date cannot be in the past (today is …)”. Nothing is saved; the server rejects it too (and also Sundays and dates outside the exam week). | ☐ |
| TC-12 | Record an invigilator absence | admin | Disruptions → Type: Invigilator absence → Invigilator: Engr. Muhammad Nauman → When: One day → Date: the Thursday of the exam week (e.g. 31 Dec) → Reason: Medical leave → Record disruption. | Message: 1 published exam is affected (his SEL-311 practical for BSE-5B on Thursday). | ☐ |
| TC-13 | Record a room closure | admin | Type: Room closure → Room: R-201 → One day → Date: the Wednesday of the exam week (e.g. 30 Dec) → Reason: Hall booked → Record disruption. | 2 published exams are affected (SEN-311 for BSE-5B and SEN-420 for BSE-7A). The dashboard now shows hard conflicts. | ☐ |
| TC-14 | Compare three repair strategies | admin | In Find repairs keep all three strategies ticked → click Find repairs. | Comparison table: Minimal perturbation moves only the 3 broken exams; Greedy also 3; Full regeneration moves almost everything (39–40 of 40). Minimal perturbation is starred. The least disruptive feasible option is starred. | ☐ |
| TC-15 | Coordinator cannot approve | coordinator | Sign in as coordinator → Repair Proposals → open the latest batch. | No Approve button, only Reject, with the note “Only administrators can approve a repair.” | ☐ |
| TC-16 | Approve and publish | admin | Sign in as admin → Repair Proposals → open the batch → on the starred row click Approve & publish → OK. | Toast: “Approved. v2 is now the published exam timetable.” Moved exams are listed From → To. | ☐ |

## F. What students and invigilators see

| ID | Test | Sign in as | Steps | Expected result | Pass |
|---|---|---|---|---|---|
| TC-17 | Student is notified | student | Sign in as student → Notifications, then My Exams. | Notice: “Your exam schedule changed for SEN-311, SEL-311…”. My Exams: SEL-311 moved Thursday → Friday, SEN-311 stays Wednesday in a new room; still one paper per day. | ☐ |
| TC-18 | Invigilator view | nauman | Sign in as nauman → My Exams and Notifications. | Only his own exams; nothing on Thursday any more (the practical is now Friday); an “exam schedule changed” notice. | ☐ |

## G. Versions, audit and evaluation

| ID | Test | Sign in as | Steps | Expected result | Pass |
|---|---|---|---|---|---|
| TC-19 | Version history and rollback | admin | Versions & Publishing → click Compare on v1 and on the new version. | Only the moved exams differ. Roll back on v1 would restore it as a new version (show the button; optional to click). | ☐ |
| TC-20 | Audit trail | admin | Open Audit Trail. | Every action above (room added/deleted, disruptions, approval, publish) with user and time. | ☐ |
| TC-21 | Benchmark | admin | Benchmark → Scenarios 4 → Run. | After about a minute: average exams moved per strategy; minimal perturbation is lowest. | ☐ |
| TC-22 | Automated tests | — | Double-click RUN-TESTS.bat in the project folder. | 17 tests run (validator, CP-SAT generation and repair, one-exam-per-day rule, date rules, API login, roles, approval flow): Passed 17, Failed 0. | ☐ |

## After the demo

- To repeat the demo, double-click **RESET-DEMO.bat** and refresh the browser.

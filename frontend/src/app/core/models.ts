export type Role = 'Admin' | 'Coordinator' | 'Faculty' | 'Student';
export type RoomType = 'Lecture' | 'Lab';
export type TimetableStatus = 'Draft' | 'Published' | 'Archived' | 'Rejected';
export type DisruptionType = 'FacultyAbsence' | 'RoomClosure' | 'SlotBlocked';
export type RepairStrategy = 'MinimalPerturbation' | 'Greedy' | 'FullRegeneration';

export interface User { id: number; username: string; displayName: string; role: Role; facultyId?: number; sectionId?: number; }
export interface LoginResponse { token: string; expires: string; user: User; }

export interface Room { id: number; code: string; name: string; capacity: number; type: RoomType; }
export interface TimeSlot { id: number; day: number; period: number; start: string; end: string; }
export interface Section { id: number; code: string; program: string; semester: number; studentCount: number; }
export interface Course { id: number; code: string; title: string; creditHours: number; requiredRoomType: RoomType; }
export interface Faculty {
  id: number; name: string; email: string; maxSessionsPerDay: number;
  unavailability: { timeSlotId: number }[]; preferences: { timeSlotId: number; weight: number }[];
}
export interface Offering {
  id: number; courseId: number; sectionId: number; facultyId: number; sessionsPerWeek: number;
  course?: Course; section?: Section; faculty?: Faculty;
}

export interface Session {
  id: number; offeringId: number; sessionIndex: number; courseCode: string; courseTitle: string; roomType: RoomType;
  sectionId: number; sectionCode: string; facultyId: number; facultyName: string;
  slotId: number; day: number; period: number; roomId: number; roomCode: string; isLocked: boolean; isCompleted: boolean;
}
export interface TimetableSummary {
  id: number; name: string; versionNumber: number; parentId?: number; status: TimetableStatus; origin: string;
  effectiveFromWeek?: number; notes?: string; qualityPenalty: number; createdAt: string; createdBy: string;
  publishedAt?: string; publishedBy?: string;
}
export interface Conflict { type: string; severity: 'Hard' | 'Soft'; message: string; sessionKeys: string[]; }
export interface Quality { sameDayRepeats: number; facultyOverload: number; latePeriodSessions: number; preferenceScore: number; total: number; }
export interface Timetable { summary: TimetableSummary; sessions: Session[]; conflicts: Conflict[]; quality?: Quality; }
export interface PublishResponse { published: boolean; timetable: TimetableSummary; conflicts: Conflict[]; }
export interface GenerateResponse { success: boolean; status: string; messages: string[]; solveMilliseconds: number; timetable?: TimetableSummary; }

export interface Disruption {
  id: number; type: DisruptionType; facultyId?: number; facultyName?: string; roomId?: number; roomCode?: string;
  day?: number; timeSlotId?: number; slotLabel?: string; week?: number; reason: string; isActive: boolean;
  createdAt: string; createdBy: string; affectedSessions: number; scope: string; date?: string;
}
export interface Proposal {
  id: number; batchId: string; baseTimetableId: number; proposedTimetableId?: number; strategy: RepairStrategy;
  status: 'Pending' | 'Approved' | 'Rejected' | 'Failed'; feasible: boolean; solverStatus: string; message: string;
  timeChanges: number; roomChanges: number; sessionsMoved: number; qualityPenalty: number; baseQualityPenalty: number;
  remainingConflicts: number; solveMilliseconds: number; week?: number; createdAt: string; createdBy: string;
}
export interface RepairBatch { batchId: string; baseTimetableId: number; baseVersion: number; baseHardConflicts: number; baseConflictMessages: string[]; proposals: Proposal[]; }
export interface Change {
  sessionKey: string; label: string; fromSlotId?: number; fromSlot?: string; fromRoom?: string;
  toSlotId?: number; toSlot?: string; toRoom?: string; timeChanged: boolean; roomChanged: boolean;
}
export interface Notification { id: number; userId?: number; title: string; message: string; isRead: boolean; createdAt: string; }
export interface AuditEntry { id: number; user: string; action: string; entity: string; entityId?: number; details: string; at: string; }

export interface BenchmarkReport {
  seed: number; baseQualityPenalty: number;
  scenarios: { number: number; description: string }[];
  runs: { scenario: number; strategy: string; status: string; feasible: boolean; timeChanges: number; roomChanges: number; sessionsMoved: number; qualityPenalty: number; milliseconds: number }[];
  summary: { strategy: string; runs: number; feasibleRuns: number; avgTimeChanges: number; avgRoomChanges: number; avgSessionsMoved: number; avgQualityPenalty: number; avgMilliseconds: number }[];
}

export const DAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];
export const STRATEGY_LABEL: Record<RepairStrategy, string> = {
  MinimalPerturbation: 'Minimal perturbation (CP-SAT)',
  Greedy: 'Greedy rescheduling',
  FullRegeneration: 'Full regeneration (CP-SAT)'
};
// ---- Exam calendar: real dates for the exam week (loaded once from /api/calendar at start-up) ----
export interface ExamCalendar { weekStart: string; weekEnd: string; today: string; days: string[]; }
let calendar: ExamCalendar | null = null;
export function setCalendar(c: ExamCalendar | null) { calendar = c; }
export function getCalendar() { return calendar; }
/** ISO date (yyyy-MM-dd) of an exam day number, e.g. 3 -> "2026-12-31". */
export function dayIso(day: number): string | null { return calendar?.days[day] ?? null; }
/** Short date of an exam day number, e.g. "31 Dec". */
export function dayDate(day: number): string {
  const iso = dayIso(day);
  return iso ? new Date(iso + 'T00:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' }) : '';
}
export function slotLabel(s?: TimeSlot): string {
  return s ? `${DAYS[s.day].slice(0, 3)} ${dayDate(s.day)} · S${s.period} (${s.start.slice(0, 5)}–${s.end.slice(0, 5)})`.replace('  ', ' ') : '';
}
export function sessionKey(s: { offeringId: number; sessionIndex: number }): string {
  return `${s.offeringId}:${s.sessionIndex}`;
}

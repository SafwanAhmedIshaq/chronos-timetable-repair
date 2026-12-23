import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import {
  AuditEntry, BenchmarkReport, Change, Conflict, Disruption, GenerateResponse, LoginResponse, Notification,
  Proposal, PublishResponse, RepairBatch, RepairStrategy, Timetable, TimetableSummary, User
} from './models';

/** Typed wrapper over the Chronos REST API. */
@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);
  private readonly base = '/api';

  login(username: string, password: string) {
    return this.http.post<LoginResponse>(`${this.base}/auth/login`, { username, password });
  }

  // Generic resource CRUD: rooms, timeslots, sections, courses, faculty, offerings.
  list<T>(resource: string) { return this.http.get<T[]>(`${this.base}/${resource}`); }
  create<T>(resource: string, body: Partial<T>) { return this.http.post<T>(`${this.base}/${resource}`, body); }
  update<T>(resource: string, id: number, body: Partial<T>) { return this.http.put<T>(`${this.base}/${resource}/${id}`, body); }
  remove(resource: string, id: number) { return this.http.delete<void>(`${this.base}/${resource}/${id}`); }
  setAvailability(facultyId: number, unavailableSlotIds: number[], preferences: { slotId: number; weight: number }[]) {
    return this.http.put(`${this.base}/faculty/${facultyId}/availability`, { unavailableSlotIds, preferences });
  }

  dashboard() { return this.http.get<any>(`${this.base}/dashboard`); }

  timetables() { return this.http.get<TimetableSummary[]>(`${this.base}/timetables`); }
  timetable(id: number) { return this.http.get<Timetable>(`${this.base}/timetables/${id}`); }
  published(mine = false) { return this.http.get<Timetable>(`${this.base}/timetables/published`, { params: { mine } }); }
  generate(name: string, timeLimitSeconds: number) {
    return this.http.post<GenerateResponse>(`${this.base}/timetables/generate`, { name, timeLimitSeconds });
  }
  clone(id: number, name?: string) { return this.http.post<TimetableSummary>(`${this.base}/timetables/${id}/clone`, { name }); }
  publish(id: number) { return this.http.post<PublishResponse>(`${this.base}/timetables/${id}/publish`, {}); }
  rollback(id: number) { return this.http.post<PublishResponse>(`${this.base}/timetables/${id}/rollback`, {}); }
  deleteTimetable(id: number) { return this.http.delete<void>(`${this.base}/timetables/${id}`); }
  diff(id: number, otherId: number) { return this.http.get<Change[]>(`${this.base}/timetables/${id}/diff/${otherId}`); }
  moveSession(timetableId: number, sessionId: number, slotId: number, roomId: number, dryRun: boolean) {
    return this.http.post<Conflict[]>(`${this.base}/timetables/${timetableId}/sessions/${sessionId}/move`, { slotId, roomId, dryRun });
  }
  setFlags(timetableId: number, sessionId: number, flags: { isLocked?: boolean; isCompleted?: boolean }) {
    return this.http.patch<void>(`${this.base}/timetables/${timetableId}/sessions/${sessionId}`, flags);
  }

  disruptions() { return this.http.get<Disruption[]>(`${this.base}/disruptions`); }
  createDisruption(body: Partial<Disruption>) { return this.http.post<Disruption>(`${this.base}/disruptions`, body); }
  resolveDisruption(id: number) { return this.http.post<void>(`${this.base}/disruptions/${id}/resolve`, {}); }
  deleteDisruption(id: number) { return this.http.delete<void>(`${this.base}/disruptions/${id}`); }

  findRepairs(week: number | null, timeLimitSeconds: number, strategies?: RepairStrategy[]) {
    return this.http.post<RepairBatch>(`${this.base}/repairs`, { week, timeLimitSeconds, strategies });
  }
  repairBatches() { return this.http.get<RepairBatch[]>(`${this.base}/repairs`); }
  repairBatch(batchId: string) { return this.http.get<RepairBatch>(`${this.base}/repairs/batch/${batchId}`); }
  proposal(id: number) { return this.http.get<{ proposal: Proposal; changes: Change[] }>(`${this.base}/repairs/${id}`); }
  approve(id: number) { return this.http.post<PublishResponse>(`${this.base}/repairs/${id}/approve`, {}); }
  reject(id: number) { return this.http.post<void>(`${this.base}/repairs/${id}/reject`, {}); }

  notifications() { return this.http.get<Notification[]>(`${this.base}/notifications`); }
  markRead(id: number) { return this.http.post<void>(`${this.base}/notifications/${id}/read`, {}); }
  audit() { return this.http.get<AuditEntry[]>(`${this.base}/audit`); }
  benchmark(scenarios: number, seed: number, timeLimitSeconds: number) {
    return this.http.post<BenchmarkReport>(`${this.base}/benchmark`, { scenarios, seed, timeLimitSeconds });
  }

  users() { return this.http.get<User[]>(`${this.base}/users`); }
  createUser(body: any) { return this.http.post<User>(`${this.base}/users`, body); }
  deleteUser(id: number) { return this.http.delete<void>(`${this.base}/users/${id}`); }
}

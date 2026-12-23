import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { forkJoin } from 'rxjs';
import { Api } from '../core/api';
import { errorMessage } from '../core/auth';
import { ToastService } from '../core/toast';
import { DAYS, Disruption, DisruptionType, Faculty, RepairStrategy, Room, STRATEGY_LABEL, TimeSlot, getCalendar, slotLabel } from '../core/models';

/** Record faculty absences, room closures and blocked slots, then ask for repairs. */
@Component({
  selector: 'app-disruptions',
  imports: [FormsModule, DatePipe],
  template: `
    <div class="page-head">
      <div><h1>Disruptions</h1><p>Events that can make the published exam timetable infeasible.</p></div>
    </div>

    <div class="grid grid-2">
      <div class="card">
        <h2>Record a disruption</h2>
        <div class="form-grid">
          <div><label>Type</label>
            <select [(ngModel)]="form.type">
              <option value="FacultyAbsence">Invigilator absence</option>
              <option value="RoomClosure">Room closure</option>
              <option value="SlotBlocked">Sitting blocked (all rooms)</option>
            </select></div>
          @if (form.type === 'FacultyAbsence') {
            <div><label>Invigilator</label><select [(ngModel)]="form.facultyId">@for (f of faculty(); track f.id) { <option [ngValue]="f.id">{{ f.name }}</option> }</select></div>
          }
          @if (form.type === 'RoomClosure') {
            <div><label>Room</label><select [(ngModel)]="form.roomId">@for (r of rooms(); track r.id) { <option [ngValue]="r.id">{{ r.code }} — {{ r.name }}</option> }</select></div>
          }
          <div><label>When</label>
            <select [(ngModel)]="form.scope">
              <option value="week">Whole week</option><option value="day">One day</option><option value="slot">One sitting</option>
            </select></div>
          @if (form.scope !== 'week') {
            <div><label>Date</label><input type="date" [(ngModel)]="form.date" (ngModelChange)="dateChanged()" [min]="cal?.today" [max]="cal?.weekEnd" [class.invalid]="!!dateError()"></div>
          }
          @if (form.scope === 'slot') {
            <div><label>Sitting</label><select [(ngModel)]="form.timeSlotId">@for (s of slotsOnDate(); track s.id) { <option [ngValue]="s.id">{{ label(s) }}</option> }</select></div>
          }
        </div>
        @if (form.scope !== 'week' && dateError()) { <div class="alert alert-danger small" style="margin-top:10px">{{ dateError() }}</div> }
        @if (cal) { <p class="small muted" style="margin-top:8px">Exam week: {{ cal.weekStart | date:'EEE d MMM' }} – {{ cal.weekEnd | date:'EEE d MMM y' }} · today is {{ cal.today | date:'d MMM y' }}</p> }
        <div class="field" style="margin-top:12px"><label>Reason</label><input [(ngModel)]="form.reason" placeholder="e.g. Medical leave, AC maintenance"></div>
        <button class="btn btn-primary" (click)="save()">Record disruption</button>
      </div>

      <div class="card">
        <h2>Find repairs</h2>
        <p class="muted">Computes alternatives for the published timetable under all active disruptions. Each is saved as a draft and compared on time changes, room changes and quality. Nothing is published until an administrator approves one.</p>
        @for (s of allStrategies; track s) {
          <label class="row" style="font-weight:normal"><input type="checkbox" class="inline" [checked]="strategies.has(s)" (change)="toggle(s)"> {{ strategyLabel[s] }}</label>
        }
        <div class="form-grid" style="margin-top:10px">
          <div><label>Solver time limit (s)</label><input type="number" min="1" max="120" [(ngModel)]="timeLimit"></div>
          <div><button class="btn btn-primary" (click)="findRepairs()" [disabled]="busy() || !strategies.size">
            @if (busy()) { <span class="spinner"></span> Solving… } @else { Find repairs } </button></div>
        </div>
      </div>
    </div>

    <div class="card" style="margin-top:16px">
      <h2>Disruption log</h2>
      <div class="table-wrap">
        <table>
          <tr><th>Type</th><th>Affects</th><th>When</th><th>Reason</th><th>Exams hit</th><th>Status</th><th></th></tr>
          @for (d of list(); track d.id) {
            <tr>
              <td>{{ typeLabel(d.type) }}</td>
              <td>{{ d.facultyName || d.roomCode || 'All rooms' }}</td>
              <td>{{ d.scope }}</td>
              <td>{{ d.reason }}<div class="small muted">{{ d.createdBy }} · {{ d.createdAt | date:'short' }}</div></td>
              <td>@if (d.isActive && d.affectedSessions) { <span class="pill pill-bad">{{ d.affectedSessions }}</span> } @else { {{ d.affectedSessions }} }</td>
              <td><span class="pill" [class]="d.isActive ? 'pill pill-warn' : 'pill'">{{ d.isActive ? 'Active' : 'Resolved' }}</span></td>
              <td class="row">
                @if (d.isActive) { <button class="btn btn-sm" (click)="resolve(d)">Resolve</button> }
                <button class="btn btn-sm btn-danger" (click)="remove(d)">Delete</button>
              </td>
            </tr>
          } @empty { <tr><td colspan="7" class="empty">No disruptions recorded.</td></tr> }
        </table>
      </div>
    </div>`
})
export class DisruptionsPage implements OnInit {
  private readonly api = inject(Api);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  protected readonly list = signal<Disruption[]>([]);
  protected readonly faculty = signal<Faculty[]>([]);
  protected readonly rooms = signal<Room[]>([]);
  protected readonly slots = signal<TimeSlot[]>([]);
  protected readonly busy = signal(false);
  protected readonly days = DAYS;
  protected readonly strategyLabel = STRATEGY_LABEL;
  protected readonly allStrategies: RepairStrategy[] = ['MinimalPerturbation', 'Greedy', 'FullRegeneration'];
  protected strategies = new Set<RepairStrategy>(this.allStrategies);
  protected timeLimit = 15;
  protected readonly cal = getCalendar();
  protected form: any = { type: 'FacultyAbsence', scope: 'day', date: this.cal?.weekStart ?? '', reason: '' };
  protected readonly dateError = signal<string | null>(null);

  /** Client-side check, mirrored by the server: no past dates, no Sundays, inside the exam week. */
  dateChanged() { this.dateError.set(this.checkDate(this.form.date)); const first = this.slotsOnDate()[0]; if (first) this.form.timeSlotId = first.id; }
  checkDate(value: string): string | null {
    if (!value) return 'Choose a date.';
    const c = this.cal; if (!c) return null;
    const fmt = (iso: string) => new Date(iso + 'T00:00:00').toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric' });
    if (value < c.today) return `The date cannot be in the past (today is ${fmt(c.today)}).`;
    if (new Date(value + 'T00:00:00').getDay() === 0) return 'There are no exams on Sunday. Exams run Monday to Saturday.';
    if (value < c.weekStart || value > c.weekEnd) return `The date must be inside the exam week (${fmt(c.weekStart)} – ${fmt(c.weekEnd)}).`;
    return null;
  }
  dayOfDate(value: string): number { return this.cal ? this.cal.days.indexOf(value) : -1; }
  slotsOnDate() { const d = this.dayOfDate(this.form.date); return this.slots().filter(s => s.day === d); }

  ngOnInit() {
    forkJoin([this.api.list<Faculty>('faculty'), this.api.list<Room>('rooms'), this.api.list<TimeSlot>('timeslots')])
      .subscribe(([f, r, s]) => {
        this.faculty.set(f); this.rooms.set(r); this.slots.set(s);
        this.form.facultyId = f[0]?.id; this.form.roomId = r[0]?.id; this.dateChanged();
      });
    this.reload();
  }

  reload() { this.api.disruptions().subscribe(d => this.list.set(d)); }
  label(s: TimeSlot) { return slotLabel(s); }
  typeLabel(t: DisruptionType) { return { FacultyAbsence: 'Invigilator absence', RoomClosure: 'Room closure', SlotBlocked: 'Slot blocked' }[t]; }
  toggle(s: RepairStrategy) { this.strategies.has(s) ? this.strategies.delete(s) : this.strategies.add(s); }

  save() {
    const f = this.form;
    if (f.scope !== 'week') {
      const err = this.checkDate(f.date);
      this.dateError.set(err);
      if (err) { this.toast.error(err); return; }
    }
    const body: Partial<Disruption> = {
      type: f.type, reason: f.reason,
      facultyId: f.type === 'FacultyAbsence' ? f.facultyId : undefined,
      roomId: f.type === 'RoomClosure' ? f.roomId : undefined,
      date: f.scope !== 'week' ? f.date : undefined,
      timeSlotId: f.scope === 'slot' ? f.timeSlotId : undefined
    };
    this.api.createDisruption(body).subscribe({
      next: d => {
        this.toast.success(d.affectedSessions ? `Recorded. ${d.affectedSessions} published exam(s) are affected — find repairs next.` : 'Recorded. No published exams are affected.');
        this.form.reason = '';
        this.reload();
      },
      error: e => this.toast.error(errorMessage(e))
    });
  }

  resolve(d: Disruption) { this.api.resolveDisruption(d.id).subscribe(() => { this.toast.success('Marked as resolved.'); this.reload(); }); }
  remove(d: Disruption) {
    if (!confirm('Delete this disruption record?')) return;
    this.api.deleteDisruption(d.id).subscribe({ next: () => this.reload(), error: e => this.toast.error(errorMessage(e)) });
  }

  findRepairs() {
    this.busy.set(true);
    this.api.findRepairs(null, this.timeLimit, [...this.strategies]).subscribe({
      next: b => { this.busy.set(false); this.router.navigate(['/repairs', b.batchId]); },
      error: e => { this.busy.set(false); this.toast.error(errorMessage(e)); }
    });
  }
}

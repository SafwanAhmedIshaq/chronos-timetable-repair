import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { forkJoin } from 'rxjs';
import { Api } from '../core/api';
import { errorMessage } from '../core/auth';
import { ToastService } from '../core/toast';
import { DAYS, Disruption, DisruptionType, Faculty, RepairStrategy, Room, STRATEGY_LABEL, TimeSlot, slotLabel } from '../core/models';

/** Record faculty absences, room closures and blocked slots, then ask for repairs. */
@Component({
  selector: 'app-disruptions',
  imports: [FormsModule, DatePipe],
  template: `
    <div class="page-head">
      <div><h1>Disruptions</h1><p>Events that can make the published timetable infeasible.</p></div>
    </div>

    <div class="grid grid-2">
      <div class="card">
        <h2>Record a disruption</h2>
        <div class="form-grid">
          <div><label>Type</label>
            <select [(ngModel)]="form.type">
              <option value="FacultyAbsence">Faculty absence</option>
              <option value="RoomClosure">Room closure</option>
              <option value="SlotBlocked">Slot blocked (all rooms)</option>
            </select></div>
          @if (form.type === 'FacultyAbsence') {
            <div><label>Faculty member</label><select [(ngModel)]="form.facultyId">@for (f of faculty(); track f.id) { <option [ngValue]="f.id">{{ f.name }}</option> }</select></div>
          }
          @if (form.type === 'RoomClosure') {
            <div><label>Room</label><select [(ngModel)]="form.roomId">@for (r of rooms(); track r.id) { <option [ngValue]="r.id">{{ r.code }} — {{ r.name }}</option> }</select></div>
          }
          <div><label>When</label>
            <select [(ngModel)]="form.scope">
              <option value="week">Whole week</option><option value="day">One day</option><option value="slot">One time slot</option>
            </select></div>
          @if (form.scope === 'day') {
            <div><label>Day</label><select [(ngModel)]="form.day">@for (d of [0,1,2,3,4]; track d) { <option [ngValue]="d">{{ days[d] }}</option> }</select></div>
          }
          @if (form.scope === 'slot') {
            <div><label>Time slot</label><select [(ngModel)]="form.timeSlotId">@for (s of slots(); track s.id) { <option [ngValue]="s.id">{{ label(s) }}</option> }</select></div>
          }
          <div><label>Teaching week (optional)</label><input type="number" min="1" max="20" [(ngModel)]="form.week" placeholder="e.g. 7"></div>
        </div>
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
          <div><label>Week (optional)</label><input type="number" min="1" max="20" [(ngModel)]="repairWeek"></div>
          <div><button class="btn btn-primary" (click)="findRepairs()" [disabled]="busy() || !strategies.size">
            @if (busy()) { <span class="spinner"></span> Solving… } @else { Find repairs } </button></div>
        </div>
      </div>
    </div>

    <div class="card" style="margin-top:16px">
      <h2>Disruption log</h2>
      <div class="table-wrap">
        <table>
          <tr><th>Type</th><th>Affects</th><th>When</th><th>Week</th><th>Reason</th><th>Sessions hit</th><th>Status</th><th></th></tr>
          @for (d of list(); track d.id) {
            <tr>
              <td>{{ typeLabel(d.type) }}</td>
              <td>{{ d.facultyName || d.roomCode || 'All rooms' }}</td>
              <td>{{ d.scope }}</td>
              <td>{{ d.week ?? '—' }}</td>
              <td>{{ d.reason }}<div class="small muted">{{ d.createdBy }} · {{ d.createdAt | date:'short' }}</div></td>
              <td>@if (d.isActive && d.affectedSessions) { <span class="pill pill-bad">{{ d.affectedSessions }}</span> } @else { {{ d.affectedSessions }} }</td>
              <td><span class="pill" [class]="d.isActive ? 'pill pill-warn' : 'pill'">{{ d.isActive ? 'Active' : 'Resolved' }}</span></td>
              <td class="row">
                @if (d.isActive) { <button class="btn btn-sm" (click)="resolve(d)">Resolve</button> }
                <button class="btn btn-sm btn-danger" (click)="remove(d)">Delete</button>
              </td>
            </tr>
          } @empty { <tr><td colspan="8" class="empty">No disruptions recorded.</td></tr> }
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
  protected repairWeek: number | null = null;
  protected form: any = { type: 'FacultyAbsence', scope: 'day', day: 0, reason: '' };

  ngOnInit() {
    forkJoin([this.api.list<Faculty>('faculty'), this.api.list<Room>('rooms'), this.api.list<TimeSlot>('timeslots')])
      .subscribe(([f, r, s]) => {
        this.faculty.set(f); this.rooms.set(r); this.slots.set(s);
        this.form.facultyId = f[0]?.id; this.form.roomId = r[0]?.id; this.form.timeSlotId = s[0]?.id;
      });
    this.reload();
  }

  reload() { this.api.disruptions().subscribe(d => this.list.set(d)); }
  label(s: TimeSlot) { return slotLabel(s); }
  typeLabel(t: DisruptionType) { return { FacultyAbsence: 'Faculty absence', RoomClosure: 'Room closure', SlotBlocked: 'Slot blocked' }[t]; }
  toggle(s: RepairStrategy) { this.strategies.has(s) ? this.strategies.delete(s) : this.strategies.add(s); }

  save() {
    const f = this.form;
    const body: Partial<Disruption> = {
      type: f.type, reason: f.reason, week: f.week || undefined,
      facultyId: f.type === 'FacultyAbsence' ? f.facultyId : undefined,
      roomId: f.type === 'RoomClosure' ? f.roomId : undefined,
      day: f.scope === 'day' ? f.day : undefined,
      timeSlotId: f.scope === 'slot' ? f.timeSlotId : undefined
    };
    this.api.createDisruption(body).subscribe({
      next: d => {
        this.toast.success(d.affectedSessions ? `Recorded. ${d.affectedSessions} published session(s) are affected — find repairs next.` : 'Recorded. No published sessions are affected.');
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
    this.api.findRepairs(this.repairWeek || null, this.timeLimit, [...this.strategies]).subscribe({
      next: b => { this.busy.set(false); this.router.navigate(['/repairs', b.batchId]); },
      error: e => { this.busy.set(false); this.toast.error(errorMessage(e)); }
    });
  }
}

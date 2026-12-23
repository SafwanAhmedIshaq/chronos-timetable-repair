import { DatePipe } from '@angular/common';
import { Component, OnInit, computed, effect, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../core/api';
import { AuthService, errorMessage } from '../core/auth';
import { ToastService } from '../core/toast';
import { Change, Proposal, RepairBatch, STRATEGY_LABEL, Session, TimeSlot, sessionKey } from '../core/models';
import { TimetableGridComponent } from '../shared/timetable-grid';

/** Side-by-side comparison of repair alternatives, with the moved sessions, and approve / reject. */
@Component({
  selector: 'app-repairs',
  imports: [DatePipe, RouterLink, TimetableGridComponent],
  template: `
    <div class="page-head">
      <div><h1>Repair proposals</h1><p>Compare alternatives and approve one to publish it.</p></div>
      <a class="btn" routerLink="/disruptions">← Disruptions</a>
    </div>

    @if (batch(); as b) {
      <div class="alert" [class]="b.baseHardConflicts ? 'alert alert-danger' : 'alert alert-success'">
        Repairs for published <b>v{{ b.baseVersion }}</b>.
        @if (b.baseHardConflicts) {
          Under the active disruptions it has <b>{{ b.baseHardConflicts }} hard conflict(s)</b>:
          <ul>@for (m of b.baseConflictMessages.slice(0, 6); track $index) { <li>{{ m }}</li> }</ul>
        } @else { It has no hard conflicts any more, so a repair may not be needed. }
      </div>

      <div class="card">
        <h2>Comparison</h2>
        <div class="table-wrap">
          <table>
            <tr><th>Strategy</th><th>Result</th><th>Time changes</th><th>Room changes</th><th>Sessions moved</th><th>Quality penalty</th><th>Solve time</th><th>Status</th><th></th></tr>
            @for (p of b.proposals; track p.id) {
              <tr class="clickable" [class.selected]="selected()?.id === p.id" [class.best]="p.id === bestId()" (click)="select(p)">
                <td><b>{{ label(p) }}</b>@if (p.id === bestId()) { <div class="small" style="color:var(--success)">★ Least disruptive feasible repair</div> }</td>
                <td><span class="pill" [class]="p.feasible ? 'pill pill-ok' : 'pill pill-bad'">{{ p.feasible ? 'Feasible' : p.solverStatus }}</span></td>
                <td>{{ p.feasible ? p.timeChanges : '—' }}</td>
                <td>{{ p.feasible ? p.roomChanges : '—' }}</td>
                <td><b>{{ p.feasible ? p.sessionsMoved : '—' }}</b></td>
                <td>{{ p.feasible ? p.qualityPenalty : '—' }} <span class="small muted">(was {{ p.baseQualityPenalty }})</span></td>
                <td>{{ (p.solveMilliseconds / 1000).toFixed(2) }} s</td>
                <td><span class="pill" [class]="'pill pill-' + p.status">{{ p.status }}</span></td>
                <td class="row">
                  @if (p.status === 'Pending' && p.feasible) {
                    @if (auth.isAdmin()) { <button class="btn btn-sm btn-success" (click)="approve(p); $event.stopPropagation()" [disabled]="busy()">Approve & publish</button> }
                    <button class="btn btn-sm btn-danger" (click)="reject(p); $event.stopPropagation()" [disabled]="busy()">Reject</button>
                  }
                </td>
              </tr>
            }
          </table>
        </div>
        @if (!auth.isAdmin()) { <p class="small muted" style="margin-top:8px">Only administrators can approve a repair. Coordinators can review and reject.</p> }
      </div>

      @if (selected(); as p) {
        <div class="card">
          <h2>{{ label(p) }}</h2>
          <p class="muted small">{{ p.message }}</p>
          @if (changes().length) {
            <div class="grid grid-2">
              <div class="table-wrap">
                <table>
                  <tr><th>Session</th><th>From</th><th>To</th></tr>
                  @for (c of changes(); track c.sessionKey) {
                    <tr>
                      <td><b>{{ c.label }}</b></td>
                      <td class="small">{{ c.fromSlot }}<br><span class="muted">{{ c.fromRoom }}</span></td>
                      <td class="small"><span [style.color]="c.timeChanged ? 'var(--warning)' : ''">{{ c.toSlot }}</span><br>
                        <span [style.color]="c.roomChanged ? 'var(--warning)' : ''" class="muted">{{ c.toRoom }}</span></td>
                    </tr>
                  }
                </table>
              </div>
              <div>
                <p class="small muted">Proposed timetable, all sections. Moved sessions are outlined in amber.</p>
                @if (proposed().length) {
                  <app-timetable-grid [sessions]="movedOnly() ? movedSessions() : proposed()" [slots]="slots()" [changedKeys]="changedKeys()" />
                  <label class="row small" style="margin-top:6px;font-weight:normal"><input type="checkbox" class="inline" [checked]="movedOnly()" (change)="movedOnly.set(!movedOnly())"> Show moved sessions only</label>
                }
              </div>
            </div>
          } @else if (p.feasible) { <p>No sessions need to move.</p> }
          @if (p.proposedTimetableId) { <a class="btn btn-sm" [routerLink]="['/timetable', p.proposedTimetableId]" style="margin-top:12px">Open full draft →</a> }
        </div>
      }
    } @else {
      <div class="card">
        <h2>Recent repair runs</h2>
        <table>
          <tr><th>Run</th><th>Base version</th><th>Strategies</th><th>Outcome</th></tr>
          @for (b of history(); track b.batchId) {
            <tr class="clickable" (click)="openBatch(b.batchId)">
              <td>{{ b.proposals[0].createdAt | date:'medium' }}<div class="small muted">{{ b.proposals[0].createdBy }}</div></td>
              <td>v{{ b.baseVersion }}</td>
              <td>{{ b.proposals.length }}</td>
              <td>@for (p of b.proposals; track p.id) { <span class="pill" [class]="'pill pill-' + p.status" style="margin-right:4px">{{ short(p) }}: {{ p.status }}</span> }</td>
            </tr>
          } @empty { <tr><td colspan="4" class="empty">No repairs yet. Record a disruption, then choose "Find repairs".</td></tr> }
        </table>
      </div>
    }`
})
export class RepairsPage implements OnInit {
  private readonly api = inject(Api);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  protected readonly auth = inject(AuthService);
  readonly batchId = input<string>();

  protected readonly batch = signal<RepairBatch | null>(null);
  protected readonly history = signal<RepairBatch[]>([]);
  protected readonly selected = signal<Proposal | null>(null);
  protected readonly changes = signal<Change[]>([]);
  protected readonly proposed = signal<Session[]>([]);
  protected readonly slots = signal<TimeSlot[]>([]);
  protected readonly busy = signal(false);
  protected readonly movedOnly = signal(true);

  protected readonly changedKeys = computed(() => new Set(this.changes().map(c => c.sessionKey)));
  protected readonly movedSessions = computed(() => this.proposed().filter(s => this.changedKeys().has(sessionKey(s))));
  /** Feasible proposal with the fewest moved sessions; ties broken by quality. */
  protected readonly bestId = computed(() => {
    const ok = (this.batch()?.proposals ?? []).filter(p => p.feasible);
    ok.sort((a, b) => a.sessionsMoved - b.sessionsMoved || a.qualityPenalty - b.qualityPenalty);
    return ok[0]?.id ?? null;
  });

  constructor() {
    effect(() => {
      const id = this.batchId();
      if (id) this.loadBatch(id); else { this.batch.set(null); this.api.repairBatches().subscribe(h => this.history.set(h)); }
    });
  }

  ngOnInit() { this.api.list<TimeSlot>('timeslots').subscribe(s => this.slots.set(s)); }

  label(p: Proposal) { return STRATEGY_LABEL[p.strategy]; }
  short(p: Proposal) { return { MinimalPerturbation: 'MPP', Greedy: 'Greedy', FullRegeneration: 'Full' }[p.strategy]; }
  openBatch(id: string) { this.router.navigate(['/repairs', id]); }

  loadBatch(id: string) {
    this.api.repairBatch(id).subscribe({
      next: b => {
        this.batch.set(b);
        const pick = b.proposals.find(p => p.id === this.selected()?.id) ?? b.proposals.find(p => p.id === this.bestId()) ?? b.proposals[0];
        if (pick) this.select(pick);
      },
      error: e => this.toast.error(errorMessage(e))
    });
  }

  select(p: Proposal) {
    this.selected.set(p);
    this.changes.set([]);
    this.proposed.set([]);
    this.api.proposal(p.id).subscribe(d => this.changes.set(d.changes));
    if (p.proposedTimetableId) this.api.timetable(p.proposedTimetableId).subscribe(t => this.proposed.set(t.sessions));
  }

  approve(p: Proposal) {
    if (!confirm(`Approve "${this.label(p)}" and publish it? ${p.sessionsMoved} session(s) will move and affected people will be notified.`)) return;
    this.busy.set(true);
    this.api.approve(p.id).subscribe({
      next: r => { this.busy.set(false); this.toast.success(`Approved. v${r.timetable.versionNumber} is now the published timetable.`); this.loadBatch(p.batchId); },
      error: e => { this.busy.set(false); this.toast.error(errorMessage(e)); }
    });
  }

  reject(p: Proposal) {
    this.busy.set(true);
    this.api.reject(p.id).subscribe({
      next: () => { this.busy.set(false); this.toast.info('Proposal rejected.'); this.loadBatch(p.batchId); },
      error: e => { this.busy.set(false); this.toast.error(errorMessage(e)); }
    });
  }
}

import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { Api } from '../core/api';
import { errorMessage } from '../core/auth';
import { ToastService } from '../core/toast';
import { Conflict, Faculty, Room, Section, Session, TimeSlot, Timetable, TimetableSummary, slotLabel } from '../core/models';
import { TimetableGridComponent } from '../shared/timetable-grid';

type View = 'section' | 'faculty' | 'room' | 'all';

/**
 * Staff timetable workspace: browse any version by section, faculty or room; see conflicts;
 * generate a new timetable; and edit drafts by moving sessions, with a conflict check before saving.
 */
@Component({
  selector: 'app-timetable',
  imports: [FormsModule, TimetableGridComponent, RouterLink],
  template: `
    <div class="page-head">
      <div>
        <h1>Exam Timetable</h1>
        @if (t(); as t) {
          <p>v{{ t.summary.versionNumber }} · {{ t.summary.name }} · <span class="pill" [class]="'pill pill-' + t.summary.status">{{ t.summary.status }}</span>
             · quality penalty {{ t.summary.qualityPenalty }}</p>
        }
      </div>
      <div class="row">
        <select class="inline" [ngModel]="t()?.summary?.id" (ngModelChange)="open($event)">
          @for (v of versions(); track v.id) { <option [ngValue]="v.id">v{{ v.versionNumber }} — {{ v.status }} — {{ v.origin }}</option> }
        </select>
        @if (t()?.summary?.status === 'Draft') {
          <button class="btn btn-success" (click)="publish()" [disabled]="busy()">Publish</button>
        } @else if (t()) {
          <button class="btn" (click)="cloneDraft()" [disabled]="busy()">Make editable draft</button>
        }
        <button class="btn btn-primary" (click)="showGenerate.set(!showGenerate())">Generate new…</button>
      </div>
    </div>

    @if (showGenerate()) {
      <div class="card" style="margin-bottom:16px">
        <h2>Generate an exam timetable with CP-SAT</h2>
        <p class="muted">Uses all resources, faculty availability and preferences, and active disruptions. The result is saved as a draft for review.</p>
        <div class="form-grid">
          <div><label>Name</label><input [(ngModel)]="genName" placeholder="e.g. Spring 2027 draft"></div>
          <div><label>Time limit (seconds)</label><input type="number" min="1" max="300" [(ngModel)]="genLimit"></div>
          <div><button class="btn btn-primary" (click)="generate()" [disabled]="busy()">@if (busy()) { <span class="spinner"></span> Solving… } @else { Run solver }</button></div>
        </div>
        @if (genMessages().length) { <div class="alert alert-danger" style="margin-top:12px"><ul>@for (m of genMessages(); track $index) { <li>{{ m }}</li> }</ul></div> }
      </div>
    }

    @if (error()) { <div class="alert alert-danger">{{ error() }}</div> }

    @if (t(); as t) {
      <div class="card" style="margin-bottom:16px;padding:12px 16px">
        <div class="row">
          <div class="tabs" style="margin:0;border:none">
            @for (v of views; track v.id) { <button class="tab" [class.active]="view() === v.id" (click)="setView(v.id)">{{ v.label }}</button> }
          </div>
          @if (view() !== 'all') {
            <select class="inline" style="min-width:220px" [ngModel]="filterId()" (ngModelChange)="filterId.set($event)">
              @for (o of filterOptions(); track o.id) { <option [ngValue]="o.id">{{ o.label }}</option> }
            </select>
          }
          <div class="grow"></div>
          <span class="pill" [class]="hard().length ? 'pill pill-bad' : 'pill pill-ok'">{{ hard().length }} hard conflict(s)</span>
          <span class="pill pill-warn">{{ soft().length }} warning(s)</span>
        </div>
      </div>

      <div class="panel-layout">
        <div>
          <app-timetable-grid [sessions]="visible()" [slots]="slots()" [show]="view()" [conflictKeys]="conflictKeys()"
                              [editable]="true" [selectedId]="selected()?.id ?? null" (sessionClick)="select($event)" />
          @if (t.quality; as q) {
            <div class="card" style="margin-top:16px">
              <h3>Schedule quality (lower is better): {{ q.total }}</h3>
              <div class="row small muted">
                <span>Same-day exams (per section): <b>{{ q.sameDayRepeats }}</b></span>
                <span>Invigilator overload: <b>{{ q.facultyOverload }}</b></span>
                <span>Last-sitting exams: <b>{{ q.latePeriodSessions }}</b></span>
                <span>Preference score: <b>{{ q.preferenceScore }}</b></span>
              </div>
            </div>
          }
        </div>

        <div class="sticky">
          @if (selected(); as s) {
            <div class="card">
              <h2>{{ s.courseCode }} · {{ s.sectionCode }}</h2>
              <p class="muted small">{{ s.courseTitle }}<br>{{ s.facultyName }}<br>{{ s.roomType === 'Lab' ? 'Practical exam' : 'Written exam' }} · needs a {{ s.roomType }} room</p>
              <p class="small">Now: <b>{{ slotText(s.slotId) }}</b> in <b>{{ s.roomCode }}</b></p>
              @if (isDraft()) {
                @if (s.isLocked || s.isCompleted) {
                  <div class="alert alert-info small">Locked/completed exams cannot be moved.</div>
                } @else {
                  <div class="field"><label>Move to sitting</label>
                    <select [(ngModel)]="moveSlot" (ngModelChange)="check()">@for (x of slots(); track x.id) { <option [ngValue]="x.id">{{ slotText(x.id) }}</option> }</select></div>
                  <div class="field"><label>Room</label>
                    <select [(ngModel)]="moveRoom" (ngModelChange)="check()">@for (r of rooms(); track r.id) { <option [ngValue]="r.id">{{ r.code }} ({{ r.type }}, {{ r.capacity }})</option> }</select></div>
                  @if (preview(); as p) {
                    @if (newConflicts(p).length) {
                      <div class="alert alert-danger small"><b>This move would cause:</b><ul>@for (c of newConflicts(p); track $index) { <li>{{ c.message }}</li> }</ul></div>
                    } @else { <div class="alert alert-success small">No new hard conflicts.</div> }
                  }
                  <button class="btn btn-primary" (click)="saveMove()" [disabled]="busy()">Save move</button>
                }
              } @else {
                <div class="alert alert-info small">This version is {{ t.summary.status }}. Make an editable draft to change it.</div>
              }
              <div class="row" style="margin-top:12px">
                <label class="row" style="margin:0"><input type="checkbox" class="inline" [checked]="s.isLocked" (change)="flag(s, { isLocked: !s.isLocked })" [disabled]="!canFlag()"> Locked</label>
                <label class="row" style="margin:0"><input type="checkbox" class="inline" [checked]="s.isCompleted" (change)="flag(s, { isCompleted: !s.isCompleted })" [disabled]="!canFlag()"> Completed</label>
              </div>
            </div>
          }
          <div class="card">
            <h2>Conflicts</h2>
            @for (c of hard(); track $index) { <div class="alert alert-danger small">{{ c.message }}</div> }
            @for (c of soft(); track $index) { <div class="alert alert-warn small">{{ c.message }}</div> }
            @if (!t.conflicts.length) { <p class="muted">No conflicts. Every hard constraint is met.</p> }
            @if (hard().length && t.summary.status === 'Published') { <a class="btn btn-sm" routerLink="/disruptions">Find repairs →</a> }
          </div>
        </div>
      </div>
    } @else if (!error()) { <div class="empty"><span class="spinner"></span> Loading…</div> }`
})
export class TimetablePage implements OnInit {
  private readonly api = inject(Api);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  readonly id = input<string>();

  protected readonly t = signal<Timetable | null>(null);
  protected readonly versions = signal<TimetableSummary[]>([]);
  protected readonly slots = signal<TimeSlot[]>([]);
  protected readonly rooms = signal<Room[]>([]);
  protected readonly sections = signal<Section[]>([]);
  protected readonly faculty = signal<Faculty[]>([]);
  protected readonly view = signal<View>('section');
  protected readonly filterId = signal<number | null>(null);
  protected readonly selected = signal<Session | null>(null);
  protected readonly preview = signal<Conflict[] | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly showGenerate = signal(false);
  protected readonly genMessages = signal<string[]>([]);
  protected genName = '';
  protected genLimit = 15;
  protected moveSlot = 0;
  protected moveRoom = 0;

  protected readonly views: { id: View; label: string }[] = [
    { id: 'section', label: 'By section' }, { id: 'faculty', label: 'By invigilator' }, { id: 'room', label: 'By room' }, { id: 'all', label: 'Whole department' }
  ];

  protected readonly hard = computed(() => this.t()?.conflicts.filter(c => c.severity === 'Hard') ?? []);
  protected readonly soft = computed(() => this.t()?.conflicts.filter(c => c.severity === 'Soft') ?? []);
  protected readonly conflictKeys = computed(() => new Set(this.hard().flatMap(c => c.sessionKeys)));
  protected readonly isDraft = computed(() => this.t()?.summary.status === 'Draft');
  protected readonly canFlag = computed(() => ['Draft', 'Published'].includes(this.t()?.summary.status ?? ''));

  protected readonly filterOptions = computed(() => {
    switch (this.view()) {
      case 'section': return this.sections().map(s => ({ id: s.id, label: `${s.code} (${s.studentCount} students)` }));
      case 'faculty': return this.faculty().map(f => ({ id: f.id, label: f.name }));
      case 'room': return this.rooms().map(r => ({ id: r.id, label: `${r.code} — ${r.type}, ${r.capacity} seats` }));
      default: return [];
    }
  });

  protected readonly visible = computed(() => {
    const sessions = this.t()?.sessions ?? [];
    const id = this.filterId();
    switch (this.view()) {
      case 'section': return sessions.filter(s => s.sectionId === id);
      case 'faculty': return sessions.filter(s => s.facultyId === id);
      case 'room': return sessions.filter(s => s.roomId === id);
      default: return sessions;
    }
  });

  ngOnInit() {
    forkJoin([
      this.api.list<TimeSlot>('timeslots'), this.api.list<Room>('rooms'), this.api.list<Section>('sections'),
      this.api.list<Faculty>('faculty'), this.api.timetables()
    ]).subscribe({
      next: ([slots, rooms, sections, faculty, versions]) => {
        this.slots.set(slots); this.rooms.set(rooms); this.sections.set(sections); this.faculty.set(faculty); this.versions.set(versions);
        this.filterId.set(sections[0]?.id ?? null);
        const wanted = this.id() ? +this.id()! : (versions.find(v => v.status === 'Published') ?? versions[0])?.id;
        if (wanted) this.load(wanted); else this.error.set('No exam timetable exists yet. Use "Generate new…".');
      },
      error: e => this.error.set(errorMessage(e))
    });
  }

  open(id: number) { this.router.navigate(['/timetable', id]); this.load(id); }

  load(id: number) {
    this.api.timetable(id).subscribe({
      next: t => {
        this.t.set(t); this.error.set('');
        const sel = this.selected();
        this.selected.set(sel ? t.sessions.find(s => s.id === sel.id) ?? null : null);
        this.preview.set(null);
      },
      error: e => this.error.set(errorMessage(e))
    });
  }

  setView(v: View) {
    this.view.set(v);
    this.filterId.set(this.filterOptions()[0]?.id ?? null);
  }

  select(s: Session) {
    this.selected.set(s);
    this.moveSlot = s.slotId;
    this.moveRoom = s.roomId;
    this.preview.set(null);
  }

  slotText(id: number) { return slotLabel(this.slots().find(s => s.id === id)); }

  /** Dry-run the move on the server, which runs the independent validator. */
  check() {
    const s = this.selected(), t = this.t();
    if (!s || !t) return;
    this.api.moveSession(t.summary.id, s.id, this.moveSlot, this.moveRoom, true).subscribe({
      next: c => this.preview.set(c), error: e => this.toast.error(errorMessage(e))
    });
  }

  /** Hard conflicts the move would add, ignoring those the timetable already had. */
  newConflicts(after: Conflict[]) {
    const before = new Set(this.hard().map(c => c.message));
    return after.filter(c => c.severity === 'Hard' && !before.has(c.message));
  }

  saveMove() {
    const s = this.selected(), t = this.t();
    if (!s || !t) return;
    this.busy.set(true);
    this.api.moveSession(t.summary.id, s.id, this.moveSlot, this.moveRoom, false).subscribe({
      next: c => {
        this.busy.set(false);
        const hard = c.filter(x => x.severity === 'Hard').length;
        hard ? this.toast.error(`Saved, but the draft has ${hard} hard conflict(s). It cannot be published until they are fixed.`) : this.toast.success('Exam moved.');
        this.load(t.summary.id);
      },
      error: e => { this.busy.set(false); this.toast.error(errorMessage(e)); }
    });
  }

  flag(s: Session, flags: { isLocked?: boolean; isCompleted?: boolean }) {
    const t = this.t()!;
    this.api.setFlags(t.summary.id, s.id, flags).subscribe({
      next: () => { this.toast.success('Exam updated.'); this.load(t.summary.id); },
      error: e => this.toast.error(errorMessage(e))
    });
  }

  generate() {
    this.busy.set(true);
    this.genMessages.set([]);
    this.api.generate(this.genName, this.genLimit).subscribe({
      next: r => {
        this.busy.set(false);
        if (r.success && r.timetable) {
          this.toast.success(`${r.status} timetable found in ${(r.solveMilliseconds / 1000).toFixed(1)} s. Saved as draft v${r.timetable.versionNumber}.`);
          this.showGenerate.set(false);
          this.refreshVersions(r.timetable.id);
        } else {
          this.genMessages.set(r.messages);
          this.toast.error(`Solver result: ${r.status}. Nothing was saved.`);
        }
      },
      error: e => { this.busy.set(false); this.toast.error(errorMessage(e)); }
    });
  }

  cloneDraft() {
    this.api.clone(this.t()!.summary.id).subscribe({
      next: v => { this.toast.success(`Draft v${v.versionNumber} created.`); this.refreshVersions(v.id); },
      error: e => this.toast.error(errorMessage(e))
    });
  }

  publish() {
    const t = this.t()!;
    if (!confirm(`Publish v${t.summary.versionNumber}? It replaces the current official exam timetable and notifies affected invigilators and students.`)) return;
    this.busy.set(true);
    this.api.publish(t.summary.id).subscribe({
      next: () => { this.busy.set(false); this.toast.success(`v${t.summary.versionNumber} is now published.`); this.refreshVersions(t.summary.id); },
      error: e => { this.busy.set(false); this.toast.error(errorMessage(e) || 'Publishing was blocked by hard conflicts.'); this.load(t.summary.id); }
    });
  }

  private refreshVersions(openId: number) {
    this.api.timetables().subscribe(v => { this.versions.set(v); this.open(openId); });
  }
}

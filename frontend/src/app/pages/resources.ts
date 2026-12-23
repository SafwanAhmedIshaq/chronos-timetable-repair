import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { Api } from '../core/api';
import { errorMessage } from '../core/auth';
import { ToastService } from '../core/toast';
import { Course, DAYS, Faculty, Room, Section, TimeSlot } from '../core/models';

interface Field { key: string; label: string; type: 'text' | 'number' | 'time' | 'select'; options?: () => { value: any; label: string }[]; }
interface ResourceDef { id: string; label: string; endpoint: string; fields: Field[]; columns: { label: string; value: (x: any) => string }[]; blank: () => any; }

/** One configurable table-and-form editor for every academic resource. */
@Component({
  selector: 'app-resources',
  imports: [FormsModule],
  template: `
    <div class="page-head"><div><h1>Academic resources</h1><p>Courses, faculty (invigilators), sections, exam rooms, sittings and who teaches what.</p></div></div>
    <div class="tabs">
      @for (d of defs; track d.id) { <button class="tab" [class.active]="active().id === d.id" (click)="switchTo(d)">{{ d.label }} <span class="muted small">({{ rows(d.id).length }})</span></button> }
    </div>

    <div class="panel-layout">
      <div class="card" style="padding:0">
        <div class="table-wrap">
          <table>
            <tr>@for (c of active().columns; track c.label) { <th>{{ c.label }}</th> }<th></th></tr>
            @for (r of rows(active().id); track r.id) {
              <tr class="clickable" [class.selected]="editing()?.id === r.id" (click)="edit(r)">
                @for (c of active().columns; track c.label) { <td>{{ c.value(r) }}</td> }
                <td><button class="btn btn-sm btn-danger" (click)="remove(r); $event.stopPropagation()">Delete</button></td>
              </tr>
            }
          </table>
        </div>
      </div>

      <div class="sticky">
        <div class="card">
          <h2>{{ editing()?.id ? 'Edit' : 'Add' }} {{ singular() }}</h2>
          @if (editing(); as e) {
            @for (f of active().fields; track f.key) {
              <div class="field"><label>{{ f.label }}</label>
                @switch (f.type) {
                  @case ('select') { <select [(ngModel)]="e[f.key]">@for (o of f.options!(); track o.value) { <option [ngValue]="o.value">{{ o.label }}</option> }</select> }
                  @case ('number') { <input type="number" [(ngModel)]="e[f.key]"> }
                  @case ('time') { <input type="time" [(ngModel)]="e[f.key]"> }
                  @default { <input [(ngModel)]="e[f.key]"> }
                }
              </div>
            }
            <div class="row">
              <button class="btn btn-primary" (click)="save()">Save</button>
              <button class="btn" (click)="edit(null)">New</button>
            </div>
          }
        </div>

        @if (active().id === 'faculty' && editing()?.id) {
          <div class="card">
            <h2>Availability & preferences</h2>
            <p class="small muted">Click a slot to cycle: available → <b style="color:var(--danger)">unavailable</b> (hard) → <b style="color:var(--warning)">avoid</b> (soft) → <b style="color:var(--success)">prefer</b> (soft).</p>
            <table class="small">
              <tr><th></th>@for (d of slotDays(); track d) { <th>{{ dayNames[d].slice(0,3) }}</th> }</tr>
              @for (p of slotPeriods(); track p) {
                <tr><td>P{{ p }}</td>
                  @for (d of slotDays(); track d) {
                    @if (slotAt(d, p); as s) {
                      <td style="cursor:pointer;text-align:center;padding:6px" [style.background]="availColor(s.id)" (click)="cycle(s.id)">{{ availMark(s.id) }}</td>
                    } @else { <td></td> }
                  }
                </tr>
              }
            </table>
            <button class="btn btn-primary btn-sm" style="margin-top:10px" (click)="saveAvailability()">Save availability</button>
          </div>
        }
      </div>
    </div>`
})
export class ResourcesPage implements OnInit {
  private readonly api = inject(Api);
  private readonly toast = inject(ToastService);
  protected readonly dayNames = DAYS;
  private readonly data = signal<Record<string, any[]>>({});
  protected readonly editing = signal<any>(null);
  /** slotId -> 'X' unavailable, or a preference weight */
  protected readonly avail = signal<Map<number, 'X' | number>>(new Map());

  private opts = (key: string, label: (x: any) => string) => () => (this.data()[key] ?? []).map(x => ({ value: x.id, label: label(x) }));
  private roomTypes = () => [{ value: 'Lecture', label: 'Lecture' }, { value: 'Lab', label: 'Lab' }];

  protected readonly defs: ResourceDef[] = [
    { id: 'offerings', label: 'Offerings', endpoint: 'offerings',
      fields: [
        { key: 'courseId', label: 'Course', type: 'select', options: this.opts('courses', c => `${c.code} ${c.title}`) },
        { key: 'sectionId', label: 'Section', type: 'select', options: this.opts('sections', s => s.code) },
        { key: 'facultyId', label: 'Faculty', type: 'select', options: this.opts('faculty', f => f.name) },
        { key: 'sessionsPerWeek', label: 'Exam papers', type: 'number' }],
      columns: [
        { label: 'Section', value: o => o.section?.code }, { label: 'Course', value: o => `${o.course?.code} ${o.course?.title}` },
        { label: 'Faculty', value: o => o.faculty?.name }, { label: 'Papers', value: o => o.sessionsPerWeek }],
      blank: () => ({ sessionsPerWeek: 2 }) },
    { id: 'courses', label: 'Courses', endpoint: 'courses',
      fields: [{ key: 'code', label: 'Code', type: 'text' }, { key: 'title', label: 'Title', type: 'text' },
        { key: 'creditHours', label: 'Credit hours', type: 'number' }, { key: 'requiredRoomType', label: 'Room type', type: 'select', options: this.roomTypes }],
      columns: [{ label: 'Code', value: c => c.code }, { label: 'Title', value: c => c.title }, { label: 'CH', value: c => c.creditHours }, { label: 'Room', value: c => c.requiredRoomType }],
      blank: () => ({ creditHours: 3, requiredRoomType: 'Lecture' }) },
    { id: 'faculty', label: 'Faculty', endpoint: 'faculty',
      fields: [{ key: 'name', label: 'Name', type: 'text' }, { key: 'email', label: 'Email', type: 'text' }, { key: 'maxSessionsPerDay', label: 'Max invigilations per day', type: 'number' }],
      columns: [{ label: 'Name', value: f => f.name }, { label: 'Email', value: f => f.email }, { label: 'Max/day', value: f => f.maxSessionsPerDay },
        { label: 'Unavailable', value: f => `${f.unavailability?.length ?? 0} slot(s)` }],
      blank: () => ({ maxSessionsPerDay: 3 }) },
    { id: 'sections', label: 'Sections', endpoint: 'sections',
      fields: [{ key: 'code', label: 'Code', type: 'text' }, { key: 'program', label: 'Program', type: 'text' },
        { key: 'semester', label: 'Semester', type: 'number' }, { key: 'studentCount', label: 'Students', type: 'number' }],
      columns: [{ label: 'Code', value: s => s.code }, { label: 'Program', value: s => s.program }, { label: 'Semester', value: s => s.semester }, { label: 'Students', value: s => s.studentCount }],
      blank: () => ({ program: 'BS Software Engineering', semester: 1, studentCount: 40 }) },
    { id: 'rooms', label: 'Rooms', endpoint: 'rooms',
      fields: [{ key: 'code', label: 'Code', type: 'text' }, { key: 'name', label: 'Name', type: 'text' },
        { key: 'capacity', label: 'Capacity', type: 'number' }, { key: 'type', label: 'Type', type: 'select', options: this.roomTypes }],
      columns: [{ label: 'Code', value: r => r.code }, { label: 'Name', value: r => r.name }, { label: 'Type', value: r => r.type }, { label: 'Capacity', value: r => r.capacity }],
      blank: () => ({ capacity: 40, type: 'Lecture' }) },
    { id: 'timeslots', label: 'Time slots', endpoint: 'timeslots',
      fields: [{ key: 'day', label: 'Day', type: 'select', options: () => [0, 1, 2, 3, 4, 5].map(d => ({ value: d, label: DAYS[d] })) },
        { key: 'period', label: 'Sitting', type: 'number' }, { key: 'start', label: 'Start', type: 'time' }, { key: 'end', label: 'End', type: 'time' }],
      columns: [{ label: 'Day', value: s => DAYS[s.day] }, { label: 'Sitting', value: s => s.period }, { label: 'Time', value: s => `${s.start.slice(0, 5)}–${s.end.slice(0, 5)}` }],
      blank: () => ({ day: 0, period: 1, start: '09:00', end: '11:00' }) },
  ];
  protected readonly active = signal<ResourceDef>(this.defs[0]);

  protected readonly slots = computed(() => (this.data()['timeslots'] ?? []) as TimeSlot[]);
  protected readonly slotDays = computed(() => [...new Set(this.slots().map(s => s.day))].sort());
  protected readonly slotPeriods = computed(() => [...new Set(this.slots().map(s => s.period))].sort((a, b) => a - b));

  ngOnInit() { this.loadAll(); }

  rows(id: string) { return this.data()[id] ?? []; }
  singular() { return this.active().label.toLowerCase().replace(/s$/, ''); }

  loadAll() {
    forkJoin(Object.fromEntries(this.defs.map(d => [d.id, this.api.list<any>(d.endpoint)]))).subscribe({
      next: all => { this.data.set(all as Record<string, any[]>); if (!this.editing()) this.edit(null); },
      error: e => this.toast.error(errorMessage(e))
    });
  }

  switchTo(d: ResourceDef) { this.active.set(d); this.edit(null); }

  edit(row: any) {
    const copy = row ? { ...row } : this.active().blank();
    if (copy.start) copy.start = copy.start.slice(0, 5);
    if (copy.end) copy.end = copy.end.slice(0, 5);
    this.editing.set(copy);
    if (this.active().id === 'faculty' && row) {
      const f = row as Faculty;
      const m = new Map<number, 'X' | number>();
      f.unavailability.forEach(u => m.set(u.timeSlotId, 'X'));
      f.preferences.forEach(p => m.set(p.timeSlotId, p.weight));
      this.avail.set(m);
    }
  }

  save() {
    const def = this.active();
    const body = { ...this.editing() };
    if (def.id === 'timeslots') { body.start = this.time(body.start); body.end = this.time(body.end); }
    const req = body.id ? this.api.update(def.endpoint, body.id, body) : this.api.create(def.endpoint, body);
    req.subscribe({
      next: (saved: any) => { this.toast.success('Saved.'); this.loadAll(); this.editing.set({ ...body, id: saved.id }); },
      error: e => this.toast.error(errorMessage(e))
    });
  }

  remove(row: any) {
    if (!confirm('Delete this record?')) return;
    this.api.remove(this.active().endpoint, row.id).subscribe({
      next: () => { this.toast.success('Deleted.'); this.loadAll(); this.edit(null); },
      error: e => this.toast.error(errorMessage(e))
    });
  }

  slotAt(day: number, period: number) { return this.slots().find(s => s.day === day && s.period === period); }
  availMark(id: number) { const v = this.avail().get(id); return v === 'X' ? '✕' : v === undefined ? '' : v > 0 ? `+${v}` : `${v}`; }
  availColor(id: number) {
    const v = this.avail().get(id);
    return v === 'X' ? 'var(--danger-soft)' : v === undefined ? '' : v > 0 ? 'var(--success-soft)' : 'var(--warning-soft)';
  }
  cycle(id: number) {
    const m = new Map(this.avail());
    const v = m.get(id);
    if (v === undefined) m.set(id, 'X'); else if (v === 'X') m.set(id, -2); else if (v < 0) m.set(id, 2); else m.delete(id);
    this.avail.set(m);
  }
  saveAvailability() {
    const id = this.editing().id;
    const unavailable = [...this.avail()].filter(([, v]) => v === 'X').map(([k]) => k);
    const prefs = [...this.avail()].filter(([, v]) => v !== 'X').map(([k, v]) => ({ slotId: k, weight: v as number }));
    this.api.setAvailability(id, unavailable, prefs).subscribe({
      next: () => { this.toast.success('Availability saved. It applies to the next generation or repair.'); this.loadAll(); },
      error: e => this.toast.error(errorMessage(e))
    });
  }

  private time(v: string) { return v && v.length === 5 ? `${v}:00` : v; }
}

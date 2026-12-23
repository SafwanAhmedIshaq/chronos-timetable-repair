import { Component, computed, input, output } from '@angular/core';
import { DAYS, Session, TimeSlot, dayDate, sessionKey } from '../core/models';

/**
 * Week grid: periods down, days across. Shows whatever sessions it is given, highlights
 * sessions in conflict (red) or changed by a repair (amber), and emits clicks for editing.
 */
@Component({
  selector: 'app-timetable-grid',
  template: `
    <div class="tt" [style.--days]="days().length">
      <div class="tt-head">Sitting</div>
      @for (d of days(); track d) { <div class="tt-head">{{ dayNames[d] }}@if (date(d)) { <div class="tt-date">{{ date(d) }}</div> }</div> }
      @for (p of periods(); track p.period) {
        <div class="tt-time"><b>Sitting {{ p.period }}</b>{{ p.start }}–{{ p.end }}</div>
        @for (d of days(); track d) {
          <div class="tt-cell">
            @for (s of cell(d, p.period); track s.id) {
              <div class="chip" [style.--c]="color(s.courseCode)"
                   [class.editable]="editable()"
                   [class.conflict]="conflictKeys().has(key(s))"
                   [class.changed]="changedKeys().has(key(s))"
                   [class.selected]="selectedId() === s.id"
                   [title]="s.courseTitle + ' — ' + s.facultyName"
                   (click)="sessionClick.emit(s)">
                <span class="flags">{{ s.isLocked ? '🔒' : '' }}{{ s.isCompleted ? '✓' : '' }}</span>
                <b>{{ s.courseCode }}</b>
                <div class="meta">
                  @if (show() !== 'section') { {{ s.sectionCode }} · }
                  @if (show() !== 'room') { {{ s.roomCode }} }
                </div>
                @if (show() !== 'faculty') { <div class="meta">{{ s.facultyName }}</div> }
              </div>
            }
          </div>
        }
      }
    </div>`
})
export class TimetableGridComponent {
  readonly sessions = input.required<Session[]>();
  readonly slots = input.required<TimeSlot[]>();
  /** Which dimension the grid is filtered by, so that field is not repeated on every chip. */
  readonly show = input<'section' | 'faculty' | 'room' | 'all'>('all');
  readonly conflictKeys = input<Set<string>>(new Set());
  readonly changedKeys = input<Set<string>>(new Set());
  readonly editable = input(false);
  readonly selectedId = input<number | null>(null);
  readonly sessionClick = output<Session>();

  protected readonly dayNames = DAYS;
  protected date(d: number) { return dayDate(d); }
  protected readonly days = computed(() => [...new Set(this.slots().map(s => s.day))].sort());
  protected readonly periods = computed(() => {
    const map = new Map<number, { period: number; start: string; end: string }>();
    for (const s of this.slots())
      if (!map.has(s.period)) map.set(s.period, { period: s.period, start: s.start.slice(0, 5), end: s.end.slice(0, 5) });
    return [...map.values()].sort((a, b) => a.period - b.period);
  });
  private readonly byCell = computed(() => {
    const map = new Map<string, Session[]>();
    for (const s of this.sessions()) {
      const k = `${s.day}-${s.period}`;
      map.set(k, [...(map.get(k) ?? []), s]);
    }
    return map;
  });

  protected cell(day: number, period: number) { return this.byCell().get(`${day}-${period}`) ?? []; }
  protected key(s: Session) { return sessionKey(s); }

  /** Stable colour per course code. */
  protected color(code: string): string {
    let h = 0;
    for (const ch of code) h = (h * 31 + ch.charCodeAt(0)) % 360;
    return `hsl(${h}, 62%, 45%)`;
  }
}

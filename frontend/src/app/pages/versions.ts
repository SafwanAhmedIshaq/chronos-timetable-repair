import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../core/api';
import { AuthService, errorMessage } from '../core/auth';
import { ToastService } from '../core/toast';
import { Change, TimetableSummary } from '../core/models';

/** Version history: publish drafts, roll back to earlier versions, compare two versions. */
@Component({
  selector: 'app-versions',
  imports: [DatePipe, RouterLink],
  template: `
    <div class="page-head">
      <div><h1>Versions & publishing</h1><p>Every generated, edited, repaired or restored exam timetable is kept as a version.</p></div>
    </div>
    <div class="card">
      <div class="table-wrap">
        <table>
          <tr><th>Version</th><th>Name</th><th>Origin</th><th>Status</th><th>Quality</th><th>Created</th><th>Published</th><th>Actions</th></tr>
          @for (v of versions(); track v.id) {
            <tr [class.selected]="compare().includes(v.id)">
              <td><b>v{{ v.versionNumber }}</b>@if (v.parentId) { <div class="small muted">from #{{ v.parentId }}</div> }</td>
              <td><a [routerLink]="['/timetable', v.id]">{{ v.name }}</a></td>
              <td class="small">{{ v.origin }}</td>
              <td><span class="pill" [class]="'pill pill-' + v.status">{{ v.status }}</span></td>
              <td>{{ v.qualityPenalty }}</td>
              <td class="small">{{ v.createdAt | date:'short' }}<br><span class="muted">{{ v.createdBy }}</span></td>
              <td class="small">{{ v.publishedAt ? (v.publishedAt | date:'short') : '—' }}</td>
              <td class="row">
                <button class="btn btn-sm" (click)="toggleCompare(v.id)">{{ compare().includes(v.id) ? 'Unselect' : 'Compare' }}</button>
                @if (v.status === 'Draft') {
                  <button class="btn btn-sm btn-success" (click)="publish(v)">Publish</button>
                  <button class="btn btn-sm btn-danger" (click)="remove(v)">Delete</button>
                }
                @if ((v.status === 'Archived' || v.status === 'Rejected') && auth.isAdmin()) {
                  <button class="btn btn-sm" (click)="rollback(v)">Roll back to this</button>
                }
              </td>
            </tr>
          }
        </table>
      </div>
    </div>

    @if (compare().length === 2) {
      <div class="card">
        <h2>Differences between v{{ ver(compare()[0]) }} and v{{ ver(compare()[1]) }}: {{ diff().length }} session(s)</h2>
        <table>
          <tr><th>Exam</th><th>v{{ ver(compare()[0]) }}</th><th>v{{ ver(compare()[1]) }}</th></tr>
          @for (c of diff(); track c.sessionKey) {
            <tr><td><b>{{ c.label }}</b></td><td class="small">{{ c.fromSlot }} · {{ c.fromRoom }}</td>
                <td class="small">{{ c.toSlot }} · {{ c.toRoom }}</td></tr>
          } @empty { <tr><td colspan="3" class="muted">The two versions are identical.</td></tr> }
        </table>
      </div>
    } @else { <p class="muted small" style="margin-top:12px">Select two versions with "Compare" to see what changed.</p> }`
})
export class VersionsPage implements OnInit {
  private readonly api = inject(Api);
  private readonly toast = inject(ToastService);
  protected readonly auth = inject(AuthService);
  protected readonly versions = signal<TimetableSummary[]>([]);
  protected readonly compare = signal<number[]>([]);
  protected readonly diff = signal<Change[]>([]);

  ngOnInit() { this.reload(); }
  reload() { this.api.timetables().subscribe(v => this.versions.set(v)); }
  ver(id: number) { return this.versions().find(v => v.id === id)?.versionNumber; }

  toggleCompare(id: number) {
    const c = this.compare().includes(id) ? this.compare().filter(x => x !== id) : [...this.compare(), id].slice(-2);
    this.compare.set(c);
    if (c.length === 2) {
      const [a, b] = [...c].sort((x, y) => (this.ver(x) ?? 0) - (this.ver(y) ?? 0));
      this.compare.set([a, b]);
      this.api.diff(a, b).subscribe(d => this.diff.set(d));
    }
  }

  publish(v: TimetableSummary) {
    if (!confirm(`Publish v${v.versionNumber}?`)) return;
    this.api.publish(v.id).subscribe({
      next: () => { this.toast.success(`v${v.versionNumber} published.`); this.reload(); },
      error: e => this.toast.error(errorMessage(e) + ' Open it to see the conflicts.')
    });
  }

  rollback(v: TimetableSummary) {
    if (!confirm(`Restore v${v.versionNumber}? It is copied into a new version and published if it is still valid.`)) return;
    this.api.rollback(v.id).subscribe({
      next: r => { this.toast.success(`Restored as v${r.timetable.versionNumber}.`); this.reload(); },
      error: e => { this.toast.error('Rollback blocked: that version conflicts with current constraints. It was kept as a draft.'); this.reload(); }
    });
  }

  remove(v: TimetableSummary) {
    if (!confirm(`Delete draft v${v.versionNumber}?`)) return;
    this.api.deleteTimetable(v.id).subscribe({ next: () => this.reload(), error: e => this.toast.error(errorMessage(e)) });
  }
}

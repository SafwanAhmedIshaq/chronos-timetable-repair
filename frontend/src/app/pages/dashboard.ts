import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../core/api';
import { AuthService, errorMessage } from '../core/auth';

@Component({
  selector: 'app-dashboard',
  imports: [RouterLink, DatePipe],
  template: `
    <div class="page-head">
      <div><h1>Dashboard</h1><p>Welcome, {{ auth.user()?.displayName }}.</p></div>
      @if (auth.isStaff()) {
        <div class="row">
          <a class="btn" routerLink="/disruptions">Record disruption</a>
          <a class="btn btn-primary" routerLink="/timetable">Open timetable</a>
        </div>
      }
    </div>
    @if (error()) { <div class="alert alert-danger">{{ error() }}</div> }
    @if (d(); as d) {
      @if (d.published) {
        <div class="alert" [class]="d.hardConflicts > 0 ? 'alert alert-danger' : 'alert alert-success'">
          <b>Published: v{{ d.published.versionNumber }} — {{ d.published.name }}</b>
          (published {{ d.published.publishedAt | date:'medium' }} by {{ d.published.publishedBy }}).
          @if (d.hardConflicts > 0) {
            It now has <b>{{ d.hardConflicts }} hard conflict(s)</b> caused by active disruptions.
            @if (auth.isStaff()) { <a routerLink="/disruptions">Find repairs →</a> }
            <ul>@for (m of d.conflictMessages; track $index) { <li>{{ m }}</li> }</ul>
          } @else { It satisfies every hard constraint. }
        </div>
      } @else {
        <div class="alert alert-warn">No timetable is published yet. @if (auth.isStaff()) { <a routerLink="/timetable">Generate one →</a> }</div>
      }

      <div class="grid grid-4">
        <div class="card"><div class="stat-label">Scheduled sessions</div><div class="stat-value">{{ d.counts.sessions }}</div><div class="stat-sub">{{ d.counts.offerings }} course offerings</div></div>
        <div class="card"><div class="stat-label">Hard conflicts</div><div class="stat-value" [style.color]="d.hardConflicts ? 'var(--danger)' : 'var(--success)'">{{ d.hardConflicts }}</div><div class="stat-sub">{{ d.softWarnings }} soft warning(s)</div></div>
        <div class="card"><div class="stat-label">Active disruptions</div><div class="stat-value">{{ d.activeDisruptions }}</div><div class="stat-sub">{{ d.pendingProposals }} repair proposal(s) pending</div></div>
        <div class="card"><div class="stat-label">Room utilisation</div><div class="stat-value">{{ d.roomUtilisation }}%</div><div class="bar" style="margin-top:8px"><div [style.width.%]="d.roomUtilisation"></div></div></div>
      </div>

      <div class="grid grid-2" style="margin-top:16px">
        <div class="card">
          <h2>Academic resources</h2>
          <table>
            <tr><td>Sections</td><td><b>{{ d.counts.sections }}</b></td><td>Faculty</td><td><b>{{ d.counts.faculty }}</b></td></tr>
            <tr><td>Courses</td><td><b>{{ d.counts.courses }}</b></td><td>Rooms</td><td><b>{{ d.counts.rooms }}</b></td></tr>
            <tr><td>Time slots / week</td><td><b>{{ d.counts.timeSlots }}</b></td><td>Timetable versions</td><td><b>{{ d.versions }}</b></td></tr>
          </table>
        </div>
        @if (auth.isStaff()) {
          <div class="card">
            <h2>Recent activity</h2>
            @for (a of d.recentActivity; track a.id) {
              <div style="padding:6px 0;border-bottom:1px solid var(--border)">
                <span class="pill">{{ a.action }}</span> <span class="small">{{ a.details }}</span>
                <div class="small muted">{{ a.user }} · {{ a.at | date:'short' }}</div>
              </div>
            } @empty { <div class="muted">No activity yet.</div> }
          </div>
        } @else {
          <div class="card">
            <h2>Your schedule</h2>
            <p class="muted">See your classes for the week, and any changes, on My Timetable.</p>
            <a class="btn btn-primary" routerLink="/my-timetable">Open My Timetable</a>
          </div>
        }
      </div>
    } @else if (!error()) { <div class="empty"><span class="spinner"></span> Loading…</div> }`
})
export class DashboardPage implements OnInit {
  private readonly api = inject(Api);
  protected readonly auth = inject(AuthService);
  protected readonly d = signal<any>(null);
  protected readonly error = signal('');

  ngOnInit() {
    this.api.dashboard().subscribe({ next: d => this.d.set(d), error: e => this.error.set(errorMessage(e)) });
  }
}

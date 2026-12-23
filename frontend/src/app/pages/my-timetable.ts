import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { forkJoin } from 'rxjs';
import { Api } from '../core/api';
import { AuthService, errorMessage } from '../core/auth';
import { TimeSlot, Timetable } from '../core/models';
import { TimetableGridComponent } from '../shared/timetable-grid';

/** The published timetable for the signed-in person: their classes (faculty) or their section's (students). */
@Component({
  selector: 'app-my-timetable',
  imports: [TimetableGridComponent, DatePipe],
  template: `
    <div class="page-head">
      <div>
        <h1>My Exams</h1>
        @if (t(); as t) { <p>Official version v{{ t.summary.versionNumber }} · published {{ t.summary.publishedAt | date:'medium' }}</p> }
      </div>
      <button class="btn" (click)="print()">Print</button>
    </div>
    @if (error()) { <div class="alert alert-info">{{ error() }}</div> }
    @if (t(); as t) {
      @if (!auth.isStaff() || t.sessions.length) {
        <app-timetable-grid [sessions]="t.sessions" [slots]="slots()" [show]="auth.user()?.facultyId ? 'faculty' : auth.user()?.sectionId ? 'section' : 'all'" />
        <p class="muted small" style="margin-top:10px">{{ t.sessions.length }} exam(s) in this exam week. You are notified whenever an approved change affects them.</p>
      } @else {
        <div class="alert alert-info">Your account is not linked to a faculty member or section. Staff can browse every exam timetable on the Exam Timetable page.</div>
      }
    }`
})
export class MyTimetablePage implements OnInit {
  private readonly api = inject(Api);
  protected readonly auth = inject(AuthService);
  protected readonly t = signal<Timetable | null>(null);
  protected readonly slots = signal<TimeSlot[]>([]);
  protected readonly error = signal('');

  ngOnInit() {
    forkJoin([this.api.published(true), this.api.list<TimeSlot>('timeslots')]).subscribe({
      next: ([t, slots]) => { this.t.set(t); this.slots.set(slots); },
      error: e => this.error.set(errorMessage(e))
    });
  }

  print() { window.print(); }
}

import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { Api } from '../core/api';
import { errorMessage } from '../core/auth';
import { ToastService } from '../core/toast';
import { Faculty, Section, User } from '../core/models';

@Component({
  selector: 'app-users',
  imports: [FormsModule],
  template: `
    <div class="page-head"><div><h1>Users & roles</h1><p>Admins approve repairs; coordinators manage schedules; faculty and students view published exam timetables.</p></div></div>
    <div class="panel-layout">
      <div class="card" style="padding:0">
        <table>
          <tr><th>Username</th><th>Name</th><th>Role</th><th>Linked to</th><th></th></tr>
          @for (u of users(); track u.id) {
            <tr><td class="mono">{{ u.username }}</td><td>{{ u.displayName }}</td><td><span class="pill">{{ u.role }}</span></td>
              <td>{{ link(u) }}</td>
              <td>@if (u.username !== 'admin') { <button class="btn btn-sm btn-danger" (click)="remove(u)">Delete</button> }</td></tr>
          }
        </table>
      </div>
      <div class="card">
        <h2>Add user</h2>
        <div class="field"><label>Username</label><input [(ngModel)]="form.username"></div>
        <div class="field"><label>Display name</label><input [(ngModel)]="form.displayName"></div>
        <div class="field"><label>Password (min 8)</label><input type="password" [(ngModel)]="form.password"></div>
        <div class="field"><label>Role</label>
          <select [(ngModel)]="form.role">@for (r of roles; track r) { <option [value]="r">{{ r }}</option> }</select></div>
        @if (form.role === 'Faculty') {
          <div class="field"><label>Faculty member</label><select [(ngModel)]="form.facultyId">@for (f of faculty(); track f.id) { <option [ngValue]="f.id">{{ f.name }}</option> }</select></div>
        }
        @if (form.role === 'Student') {
          <div class="field"><label>Section</label><select [(ngModel)]="form.sectionId">@for (s of sections(); track s.id) { <option [ngValue]="s.id">{{ s.code }}</option> }</select></div>
        }
        <button class="btn btn-primary" (click)="save()">Create user</button>
      </div>
    </div>`
})
export class UsersPage implements OnInit {
  private readonly api = inject(Api);
  private readonly toast = inject(ToastService);
  protected readonly users = signal<User[]>([]);
  protected readonly faculty = signal<Faculty[]>([]);
  protected readonly sections = signal<Section[]>([]);
  protected readonly roles = ['Admin', 'Coordinator', 'Faculty', 'Student'];
  protected form: any = { role: 'Student' };

  ngOnInit() {
    forkJoin([this.api.list<Faculty>('faculty'), this.api.list<Section>('sections')]).subscribe(([f, s]) => { this.faculty.set(f); this.sections.set(s); });
    this.reload();
  }
  reload() { this.api.users().subscribe(u => this.users.set(u)); }
  link(u: User) {
    if (u.facultyId) return this.faculty().find(f => f.id === u.facultyId)?.name ?? '';
    if (u.sectionId) return this.sections().find(s => s.id === u.sectionId)?.code ?? '';
    return '—';
  }
  save() {
    this.api.createUser(this.form).subscribe({
      next: () => { this.toast.success('User created.'); this.form = { role: 'Student' }; this.reload(); },
      error: e => this.toast.error(errorMessage(e))
    });
  }
  remove(u: User) {
    if (!confirm(`Delete ${u.username}?`)) return;
    this.api.deleteUser(u.id).subscribe({ next: () => this.reload(), error: e => this.toast.error(errorMessage(e)) });
  }
}

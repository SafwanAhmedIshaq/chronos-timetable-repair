import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { Api } from '../core/api';
import { AuthService, errorMessage } from '../core/auth';

@Component({
  selector: 'app-login',
  imports: [FormsModule],
  styles: `
    .wrap { min-height: 100vh; display: grid; grid-template-columns: 1.1fr 1fr; }
    .hero { background: linear-gradient(150deg, #1e1b4b, #4f46e5); color: #e0e7ff; padding: 64px; display: flex; flex-direction: column; justify-content: center; }
    .hero h1 { color: #fff; font-size: 38px; margin-bottom: 12px; }
    .hero p { font-size: 16px; max-width: 460px; line-height: 1.55; }
    .hero ul { margin-top: 20px; line-height: 2; padding-left: 18px; }
    .form { display: grid; place-items: center; padding: 32px; }
    .box { width: 100%; max-width: 360px; }
    .demo { margin-top: 20px; font-size: 12.5px; }
    .demo button { margin: 3px 4px 0 0; }
    @media (max-width: 900px) { .wrap { grid-template-columns: 1fr; } .hero { display: none; } }
  `,
  template: `
    <div class="wrap">
      <section class="hero">
        <div class="brand-mark" style="width:48px;height:48px;font-size:24px;margin-bottom:18px">C</div>
        <h1>Chronos</h1>
        <p>Examination scheduling and timetable repair. Generate clash-free exam timetables with constraint
           programming, and repair them with minimal disruption when invigilators, rooms or sittings change.</p>
        <ul>
          <li>CP-SAT exam timetable generation (no student clashes)</li>
          <li>Minimal-perturbation repair with side-by-side comparison</li>
          <li>Approval workflow, versions and rollback</li>
        </ul>
      </section>
      <section class="form">
        <form class="box" (ngSubmit)="submit()">
          <h1 style="margin-bottom:6px">Sign in</h1>
          <p class="muted" style="margin-bottom:20px">Use your Chronos account.</p>
          @if (error()) { <div class="alert alert-danger">{{ error() }}</div> }
          <div class="field"><label>Username</label><input name="u" [(ngModel)]="username" autocomplete="username" required></div>
          <div class="field"><label>Password</label><input name="p" type="password" [(ngModel)]="password" autocomplete="current-password" required></div>
          <button class="btn btn-primary" style="width:100%;justify-content:center" [disabled]="busy()">
            @if (busy()) { <span class="spinner"></span> } Sign in
          </button>
          <div class="demo muted">
            Demo accounts (password <span class="mono">Chronos&#64;123</span>):<br>
            @for (u of demo; track u) { <button type="button" class="btn btn-sm" (click)="username = u; password = 'Chronos@123'">{{ u }}</button> }
          </div>
        </form>
      </section>
    </div>`
})
export class LoginPage {
  private readonly api = inject(Api);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected username = '';
  protected password = '';
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly demo = ['admin', 'coordinator', 'nauman', 'student'];

  submit() {
    this.busy.set(true);
    this.error.set('');
    this.api.login(this.username, this.password).subscribe({
      next: res => {
        this.auth.set(res);
        this.router.navigate([this.auth.isStaff() ? '/dashboard' : '/my-timetable']);
      },
      error: err => { this.error.set(errorMessage(err)); this.busy.set(false); }
    });
  }
}

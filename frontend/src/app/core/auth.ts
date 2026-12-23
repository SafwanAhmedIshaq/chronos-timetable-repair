import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { LoginResponse, Role, User } from './models';

const STORAGE_KEY = 'chronos.session';

/** Holds the signed-in user and JWT; persisted in localStorage so a refresh keeps the session. */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly session = signal<LoginResponse | null>(this.restore());

  readonly user = computed(() => this.session()?.user ?? null);
  readonly token = computed(() => this.session()?.token ?? null);
  readonly isStaff = computed(() => ['Admin', 'Coordinator'].includes(this.user()?.role ?? ''));
  readonly isAdmin = computed(() => this.user()?.role === 'Admin');

  set(response: LoginResponse) {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(response));
    this.session.set(response);
  }

  logout() {
    localStorage.removeItem(STORAGE_KEY);
    this.session.set(null);
  }

  hasRole(...roles: Role[]): boolean {
    const role = this.user()?.role;
    return !!role && roles.includes(role);
  }

  private restore(): LoginResponse | null {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      if (!raw) return null;
      const s = JSON.parse(raw) as LoginResponse;
      return new Date(s.expires) > new Date() ? s : null;
    } catch {
      return null;
    }
  }
}

/** Adds the bearer token and sends the user back to login when it expires. */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const token = auth.token();
  const request = token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;
  return next(request).pipe(
    catchError((err: HttpErrorResponse) => {
      if (err.status === 401 && !req.url.endsWith('/auth/login')) {
        auth.logout();
        router.navigate(['/login']);
      }
      return throwError(() => err);
    })
  );
};

export const authGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.user() ? true : inject(Router).createUrlTree(['/login']);
};

export const staffGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isStaff() ? true : inject(Router).createUrlTree(['/my-timetable']);
};

/** Turns an API error into one readable sentence for the UI. */
export function errorMessage(err: unknown): string {
  if (err instanceof HttpErrorResponse) {
    if (err.status === 0) return 'Cannot reach the Chronos API. Is the backend running?';
    const body = err.error;
    if (body?.title) {
      const details = Array.isArray(body.details) ? ' ' + body.details.join(' ') : '';
      const validation = body.errors ? ' ' + Object.values(body.errors).flat().join(' ') : '';
      return body.title + details + validation;
    }
    return `Request failed (${err.status}).`;
  }
  return String(err);
}

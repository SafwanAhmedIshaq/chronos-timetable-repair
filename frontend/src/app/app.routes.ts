import { Routes } from '@angular/router';
import { authGuard, staffGuard } from './core/auth';
import { ShellComponent } from './layout/shell';
import { LoginPage } from './pages/login';

export const routes: Routes = [
  { path: 'login', component: LoginPage },
  {
    path: '',
    component: ShellComponent,
    canActivate: [authGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      { path: 'dashboard', loadComponent: () => import('./pages/dashboard').then(m => m.DashboardPage) },
      { path: 'my-timetable', loadComponent: () => import('./pages/my-timetable').then(m => m.MyTimetablePage) },
      { path: 'notifications', loadComponent: () => import('./pages/notifications').then(m => m.NotificationsPage) },
      { path: 'timetable', canActivate: [staffGuard], loadComponent: () => import('./pages/timetable').then(m => m.TimetablePage) },
      { path: 'timetable/:id', canActivate: [staffGuard], loadComponent: () => import('./pages/timetable').then(m => m.TimetablePage) },
      { path: 'versions', canActivate: [staffGuard], loadComponent: () => import('./pages/versions').then(m => m.VersionsPage) },
      { path: 'resources', canActivate: [staffGuard], loadComponent: () => import('./pages/resources').then(m => m.ResourcesPage) },
      { path: 'disruptions', canActivate: [staffGuard], loadComponent: () => import('./pages/disruptions').then(m => m.DisruptionsPage) },
      { path: 'repairs', canActivate: [staffGuard], loadComponent: () => import('./pages/repairs').then(m => m.RepairsPage) },
      { path: 'repairs/:batchId', canActivate: [staffGuard], loadComponent: () => import('./pages/repairs').then(m => m.RepairsPage) },
      { path: 'benchmark', canActivate: [staffGuard], loadComponent: () => import('./pages/benchmark').then(m => m.BenchmarkPage) },
      { path: 'audit', canActivate: [staffGuard], loadComponent: () => import('./pages/audit').then(m => m.AuditPage) },
      { path: 'users', canActivate: [staffGuard], loadComponent: () => import('./pages/users').then(m => m.UsersPage) },
    ]
  },
  { path: '**', redirectTo: '' }
];

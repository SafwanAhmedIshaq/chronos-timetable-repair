import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Api } from '../core/api';
import { AuthService } from '../core/auth';
import { Role } from '../core/models';

interface NavItem { path: string; label: string; icon: string; roles: Role[]; }

const STAFF: Role[] = ['Admin', 'Coordinator'];
const ALL: Role[] = ['Admin', 'Coordinator', 'Faculty', 'Student'];

/** Sidebar layout. Navigation entries are filtered by role. */
@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <div class="shell">
      <aside class="sidebar">
        <div class="brand">
          <div class="brand-mark">C</div>
          <div><div class="brand-name">Chronos</div><div class="brand-sub">Scheduling & Repair</div></div>
        </div>
        <nav>
          @for (group of groups(); track group.title) {
            <div class="nav-title">{{ group.title }}</div>
            @for (item of group.items; track item.path) {
              <a [routerLink]="item.path" routerLinkActive="active" class="nav-link">
                <span class="nav-icon">{{ item.icon }}</span>{{ item.label }}
                @if (item.path === '/notifications' && unread() > 0) { <span class="badge">{{ unread() }}</span> }
              </a>
            }
          }
        </nav>
        <div class="sidebar-foot">
          <div class="user-name">{{ auth.user()?.displayName }}</div>
          <div class="user-role">{{ auth.user()?.role }} · {{ auth.user()?.username }}</div>
          <button class="btn btn-ghost btn-sm" (click)="logout()">Sign out</button>
        </div>
      </aside>
      <main class="content"><router-outlet /></main>
    </div>`
})
export class ShellComponent implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  protected readonly unread = signal(0);

  private readonly nav: { title: string; items: NavItem[] }[] = [
    { title: 'Overview', items: [
      { path: '/dashboard', label: 'Dashboard', icon: '◧', roles: ALL },
      { path: '/my-timetable', label: 'My Timetable', icon: '▦', roles: ALL },
      { path: '/notifications', label: 'Notifications', icon: '✉', roles: ALL },
    ]},
    { title: 'Scheduling', items: [
      { path: '/timetable', label: 'Timetable', icon: '▤', roles: STAFF },
      { path: '/versions', label: 'Versions & Publishing', icon: '⎇', roles: STAFF },
      { path: '/resources', label: 'Academic Resources', icon: '☰', roles: STAFF },
    ]},
    { title: 'Disruptions', items: [
      { path: '/disruptions', label: 'Disruptions', icon: '⚠', roles: STAFF },
      { path: '/repairs', label: 'Repair Proposals', icon: '⚙', roles: STAFF },
      { path: '/benchmark', label: 'Benchmark', icon: '◔', roles: STAFF },
    ]},
    { title: 'Administration', items: [
      { path: '/audit', label: 'Audit Trail', icon: '☷', roles: STAFF },
      { path: '/users', label: 'Users', icon: '☺', roles: ['Admin'] },
    ]},
  ];

  protected readonly groups = computed(() => {
    const role = this.auth.user()?.role;
    return this.nav
      .map(g => ({ ...g, items: g.items.filter(i => role && i.roles.includes(role)) }))
      .filter(g => g.items.length > 0);
  });

  ngOnInit() {
    this.api.notifications().subscribe(n => this.unread.set(n.filter(x => x.userId && !x.isRead).length));
  }

  logout() {
    this.auth.logout();
    this.router.navigate(['/login']);
  }
}

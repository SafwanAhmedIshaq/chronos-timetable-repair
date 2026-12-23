import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { Api } from '../core/api';
import { Notification } from '../core/models';

@Component({
  selector: 'app-notifications',
  imports: [DatePipe],
  template: `
    <div class="page-head"><div><h1>Notifications</h1><p>Publication notices and changes that affect your classes.</p></div></div>
    <div class="card">
      @for (n of items(); track n.id) {
        <div style="padding:12px 0;border-bottom:1px solid var(--border);display:flex;gap:12px">
          <div style="width:8px;height:8px;border-radius:50%;margin-top:6px" [style.background]="n.userId && !n.isRead ? 'var(--accent)' : 'transparent'"></div>
          <div class="grow">
            <b>{{ n.title }}</b> @if (!n.userId) { <span class="pill">Everyone</span> }
            <div>{{ n.message }}</div>
            <div class="small muted">{{ n.createdAt | date:'medium' }}</div>
          </div>
          @if (n.userId && !n.isRead) { <button class="btn btn-sm" (click)="read(n)">Mark read</button> }
        </div>
      } @empty { <div class="empty">No notifications.</div> }
    </div>`
})
export class NotificationsPage implements OnInit {
  private readonly api = inject(Api);
  protected readonly items = signal<Notification[]>([]);
  ngOnInit() { this.reload(); }
  reload() { this.api.notifications().subscribe(n => this.items.set(n)); }
  read(n: Notification) { this.api.markRead(n.id).subscribe(() => this.reload()); }
}

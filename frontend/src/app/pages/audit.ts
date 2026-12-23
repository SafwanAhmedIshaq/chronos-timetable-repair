import { DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api } from '../core/api';
import { AuditEntry } from '../core/models';

@Component({
  selector: 'app-audit',
  imports: [DatePipe, FormsModule],
  template: `
    <div class="page-head">
      <div><h1>Audit trail</h1><p>Who changed what, and when.</p></div>
      <input class="inline" style="width:260px" placeholder="Filter…" [ngModel]="q()" (ngModelChange)="q.set($event)">
    </div>
    <div class="card" style="padding:0">
      <div class="table-wrap">
        <table>
          <tr><th>When</th><th>User</th><th>Action</th><th>Entity</th><th>Details</th></tr>
          @for (a of filtered(); track a.id) {
            <tr><td class="small">{{ a.at | date:'medium' }}</td><td>{{ a.user }}</td><td><span class="pill">{{ a.action }}</span></td>
                <td>{{ a.entity }}@if (a.entityId) { <span class="muted"> #{{ a.entityId }}</span> }</td><td class="small">{{ a.details }}</td></tr>
          } @empty { <tr><td colspan="5" class="empty">No entries.</td></tr> }
        </table>
      </div>
    </div>`
})
export class AuditPage implements OnInit {
  private readonly api = inject(Api);
  protected readonly items = signal<AuditEntry[]>([]);
  protected readonly q = signal('');
  protected readonly filtered = computed(() => {
    const q = this.q().toLowerCase();
    return this.items().filter(a => !q || `${a.user} ${a.action} ${a.entity} ${a.details}`.toLowerCase().includes(q));
  });
  ngOnInit() { this.api.audit().subscribe(a => this.items.set(a)); }
}

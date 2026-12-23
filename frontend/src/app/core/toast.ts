import { Component, Injectable, inject, signal } from '@angular/core';

export interface Toast { id: number; kind: 'success' | 'error' | 'info'; text: string; }

/** Small app-wide message queue for success and error feedback. */
@Injectable({ providedIn: 'root' })
export class ToastService {
  readonly toasts = signal<Toast[]>([]);
  private next = 1;

  success(text: string) { this.push('success', text); }
  error(text: string) { this.push('error', text, 8000); }
  info(text: string) { this.push('info', text); }

  dismiss(id: number) { this.toasts.update(t => t.filter(x => x.id !== id)); }

  private push(kind: Toast['kind'], text: string, ms = 4500) {
    const id = this.next++;
    this.toasts.update(t => [...t, { id, kind, text }]);
    setTimeout(() => this.dismiss(id), ms);
  }
}

@Component({
  selector: 'app-toasts',
  template: `
    <div class="toasts">
      @for (t of toast.toasts(); track t.id) {
        <div class="toast" [class]="'toast toast-' + t.kind" (click)="toast.dismiss(t.id)">{{ t.text }}</div>
      }
    </div>`
})
export class ToastsComponent {
  protected readonly toast = inject(ToastService);
}

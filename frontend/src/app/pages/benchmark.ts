import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api } from '../core/api';
import { errorMessage } from '../core/auth';
import { ToastService } from '../core/toast';
import { BenchmarkReport } from '../core/models';

const LABEL: Record<string, string> = {
  MinimalPerturbation: 'Minimal perturbation', Greedy: 'Greedy rescheduling', FullRegeneration: 'Full regeneration'
};
const COLOR: Record<string, string> = { MinimalPerturbation: '#4f46e5', Greedy: '#d97706', FullRegeneration: '#64748b' };

/** Evaluation: random reproducible disruptions, three strategies, averaged metrics. */
@Component({
  selector: 'app-benchmark',
  imports: [FormsModule],
  template: `
    <div class="page-head">
      <div><h1>Benchmark</h1><p>Compares repair against greedy rescheduling and full regeneration on random disruption scenarios. Nothing is saved.</p></div>
    </div>
    <div class="card">
      <div class="form-grid">
        <div><label>Scenarios</label><input type="number" min="1" max="50" [(ngModel)]="scenarios"></div>
        <div><label>Random seed</label><input type="number" [(ngModel)]="seed"></div>
        <div><label>CP-SAT limit per run (s)</label><input type="number" min="1" max="60" [(ngModel)]="limit"></div>
        <div><button class="btn btn-primary" (click)="run()" [disabled]="busy()">@if (busy()) { <span class="spinner"></span> Running… } @else { Run benchmark }</button></div>
      </div>
      <p class="small muted" style="margin-top:8px">Each scenario closes a random room and/or makes a random faculty member absent for a day. Estimated time: up to {{ scenarios * limit * 2 }} s.</p>
    </div>

    @if (report(); as r) {
      <div class="grid grid-3" style="margin-top:16px">
        @for (s of r.summary; track s.strategy) {
          <div class="card" [style.border-top]="'4px solid ' + color(s.strategy)">
            <div class="stat-label">{{ label(s.strategy) }}</div>
            <div class="stat-value">{{ s.avgSessionsMoved }}</div>
            <div class="stat-sub">avg. sessions moved</div>
            <table class="small" style="margin-top:10px">
              <tr><td>Feasible</td><td><b>{{ s.feasibleRuns }}/{{ s.runs }}</b></td></tr>
              <tr><td>Avg. time changes</td><td>{{ s.avgTimeChanges }}</td></tr>
              <tr><td>Avg. room changes</td><td>{{ s.avgRoomChanges }}</td></tr>
              <tr><td>Avg. quality penalty</td><td>{{ s.avgQualityPenalty }} <span class="muted">(base {{ r.baseQualityPenalty }})</span></td></tr>
              <tr><td>Avg. run time</td><td>{{ s.avgMilliseconds }} ms</td></tr>
            </table>
          </div>
        }
      </div>

      <div class="card" style="margin-top:16px">
        <h2>Sessions moved per scenario</h2>
        <div class="legend" style="margin-bottom:10px">
          @for (s of r.summary; track s.strategy) { <span [style.--sw]="color(s.strategy)">{{ label(s.strategy) }}</span> }
        </div>
        @for (sc of r.scenarios; track sc.number) {
          <div style="display:grid;grid-template-columns:260px 1fr;gap:12px;align-items:center;margin-bottom:8px">
            <div class="small"><b>#{{ sc.number }}</b> {{ sc.description }}</div>
            <div>
              @for (run of runsFor(sc.number); track run.strategy) {
                <div style="display:flex;align-items:center;gap:6px;height:14px;margin:2px 0">
                  <div [style.width.%]="run.feasible ? (run.sessionsMoved / maxMoved()) * 85 : 0" [style.background]="color(run.strategy)" style="height:10px;border-radius:3px;min-width:2px"></div>
                  <span class="small muted">{{ run.feasible ? run.sessionsMoved : run.status }}</span>
                </div>
              }
            </div>
          </div>
        }
      </div>
    }`
})
export class BenchmarkPage {
  private readonly api = inject(Api);
  private readonly toast = inject(ToastService);
  protected scenarios = 8;
  protected seed = 42;
  protected limit = 5;
  protected readonly busy = signal(false);
  protected readonly report = signal<BenchmarkReport | null>(null);
  protected readonly maxMoved = computed(() => Math.max(1, ...(this.report()?.runs.map(r => r.sessionsMoved) ?? [1])));

  label(s: string) { return LABEL[s] ?? s; }
  color(s: string) { return COLOR[s] ?? '#999'; }
  runsFor(n: number) { return this.report()?.runs.filter(r => r.scenario === n) ?? []; }

  run() {
    this.busy.set(true);
    this.api.benchmark(this.scenarios, this.seed, this.limit).subscribe({
      next: r => { this.busy.set(false); this.report.set(r); },
      error: e => { this.busy.set(false); this.toast.error(errorMessage(e)); }
    });
  }
}

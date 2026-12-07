import { Component, effect, inject, signal } from '@angular/core';
import { CommonModule, DatePipe, DecimalPipe } from '@angular/common';
import { firstValueFrom } from 'rxjs';
import { TranslatePipe } from '../../core/pipes/translate.pipe';
import { CommerceApiService } from '../../core/services/commerce-api.service';
import { SessionService } from '../../core/services/session.service';
import { AiOpsDashboardDto } from '../../core/models/api.models';

@Component({
  selector: 'app-ai-ops-dashboard',
  standalone: true,
  imports: [CommonModule, DecimalPipe, DatePipe, TranslatePipe],
  template: `
    <div class="space-y-6">
      <!-- Header -->
      <div class="flex flex-col md:flex-row md:items-center justify-between gap-3">
        <div>
          <h1 class="text-xl font-semibold cc-text-primary tracking-tight">{{ 'aiOps.title' | t }}</h1>
          <p class="text-sm cc-text-secondary mt-1">{{ 'aiOps.subtitle' | t }}</p>
        </div>
        <span class="self-start px-2.5 py-1 rounded-md text-xs font-medium cc-badge-neutral">
          {{ 'aiOps.phaseBadge' | t }}
        </span>
      </div>

      @if (dashboard(); as d) {
        <!-- 5 Minimalist KPI Stat Cards -->
        <div class="grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-5 gap-4">
          <div class="cc-card p-4">
            <p class="text-xs cc-text-secondary font-medium">{{ 'aiOps.kpi.requests' | t }}</p>
            <p class="text-2xl font-semibold tracking-tight cc-num cc-text-primary mt-1.5" dir="ltr">{{ d.totalRequests | number }}</p>
            <p class="text-[11px] cc-text-muted mt-1">{{ 'aiOps.kpi.requestsSub' | t }}</p>
          </div>

          <div class="cc-card p-4">
            <p class="text-xs cc-text-secondary font-medium">{{ 'aiOps.kpi.tokens' | t }}</p>
            <p class="text-2xl font-semibold tracking-tight cc-num cc-text-primary mt-1.5" dir="ltr">{{ d.totalTokens | number }}</p>
            <p class="text-[11px] cc-text-muted mt-1">
              <span class="cc-num" dir="ltr">{{ d.totalInputTokens | number }}</span> {{ 'aiOps.kpi.tokensIn' | t }} ·
              <span class="cc-num" dir="ltr">{{ d.totalOutputTokens | number }}</span> {{ 'aiOps.kpi.tokensOut' | t }}
            </p>
          </div>

          <div class="cc-card p-4">
            <p class="text-xs cc-text-secondary font-medium">{{ 'aiOps.kpi.cost' | t }}</p>
            <p class="text-2xl font-semibold tracking-tight cc-num cc-text-primary mt-1.5" dir="ltr">\${{ d.estimatedTotalCostUsd | number:'1.4-4' }}</p>
            <p class="text-[11px] cc-text-muted mt-1">{{ 'aiOps.kpi.costSub' | t }}</p>
          </div>

          <div class="cc-card p-4">
            <p class="text-xs cc-text-secondary font-medium">{{ 'aiOps.kpi.cacheHit' | t }}</p>
            <p class="text-2xl font-semibold tracking-tight cc-num cc-text-success mt-1.5" dir="ltr">{{ d.cacheHitRatePercent | number:'1.1-1' }}%</p>
            <p class="text-[11px] cc-text-muted mt-1">{{ 'aiOps.kpi.cacheSub' | t }}</p>
          </div>

          <div class="cc-card p-4">
            <p class="text-xs cc-text-secondary font-medium">{{ 'aiOps.kpi.latency' | t }}</p>
            <p class="text-2xl font-semibold tracking-tight cc-num cc-text-primary mt-1.5" dir="ltr">
              {{ d.averageLatencyMs | number:'1.0-0' }} <span class="text-sm font-normal cc-text-muted">ms</span>
            </p>
            <p class="text-[11px] cc-text-muted mt-1">{{ 'aiOps.kpi.latencySub' | t }}</p>
          </div>
        </div>

        <!-- Daily AI Budget Guardrail Progress Card -->
        <div class="cc-card p-4 space-y-3">
          <div class="flex flex-col sm:flex-row sm:items-center justify-between gap-2">
            <div>
              <h2 class="text-sm font-medium cc-text-primary">{{ 'aiOps.budget.title' | t }}</h2>
              <p class="text-xs cc-text-secondary mt-0.5">{{ 'aiOps.budget.subtitle' | t }}</p>
            </div>
            <div class="flex items-center gap-2.5 self-start sm:self-center">
              <span class="text-sm font-semibold cc-num cc-text-primary" dir="ltr">
                \${{ d.todaySpendUsd | number:'1.4-4' }}
                <span class="text-xs font-normal cc-text-muted">
                  / \${{ d.dailyBudgetLimitUsd | number:'1.2-2' }}
                </span>
              </span>
              <span
                class="px-2 py-0.5 rounded text-[11px] font-medium"
                [class]="d.budgetUsedPercent >= 100
                  ? 'cc-badge-danger'
                  : d.budgetUsedPercent >= 80
                    ? 'cc-badge-warning'
                    : 'cc-badge-success'">
                {{ (d.budgetUsedPercent >= 100
                  ? 'aiOps.budget.statusExhausted'
                  : d.budgetUsedPercent >= 80
                    ? 'aiOps.budget.statusWarning'
                    : 'aiOps.budget.statusHealthy') | t }}
              </span>
            </div>
          </div>

          <div class="w-full h-2 rounded-full cc-subsurface overflow-hidden">
            <div
              class="h-full rounded-full transition-all duration-300"
              [class]="d.budgetUsedPercent >= 100
                ? 'bg-rose-600'
                : d.budgetUsedPercent >= 80
                  ? 'bg-amber-600'
                  : 'bg-emerald-600'"
              [style.width.%]="d.budgetUsedPercent">
            </div>
          </div>

          <div class="flex items-center justify-between text-[11px] cc-text-muted">
            <span>
              <span class="cc-num font-medium cc-text-secondary" dir="ltr">{{ d.budgetUsedPercent | number:'1.1-1' }}%</span>
              {{ 'aiOps.budget.usedOf' | t }}
              <span class="cc-num" dir="ltr">\${{ d.dailyBudgetLimitUsd | number:'1.2-2' }}</span>
            </span>
            <span class="cc-num" dir="ltr">UTC 00:00 – 23:59</span>
          </div>
        </div>

        <!-- Audit Logs Table -->
        <div class="cc-card overflow-hidden">
          <div class="px-4 py-3 border-b cc-divider flex items-center justify-between gap-2">
            <h2 class="text-sm font-medium cc-text-primary">{{ 'aiOps.ledgerTitle' | t }}</h2>
            <span class="text-[11px] cc-num cc-text-muted" dir="ltr">GET /api/ai-ops/dashboard</span>
          </div>

          <div class="overflow-x-auto">
            <table class="w-full text-start border-collapse text-sm">
              <thead>
                <tr class="cc-table-head text-[11px] font-medium uppercase tracking-wider">
                  <th class="py-3 px-4 text-start">{{ 'aiOps.col.timestamp' | t }}</th>
                  <th class="py-3 px-4 text-start">{{ 'aiOps.col.feature' | t }}</th>
                  <th class="py-3 px-4 text-start">{{ 'aiOps.col.model' | t }}</th>
                  <th class="py-3 px-4 text-start">{{ 'aiOps.col.user' | t }}</th>
                  <th class="py-3 px-4 text-end">{{ 'aiOps.col.tokens' | t }}</th>
                  <th class="py-3 px-4 text-end">{{ 'aiOps.col.cost' | t }}</th>
                  <th class="py-3 px-4 text-end">{{ 'aiOps.col.latency' | t }}</th>
                  <th class="py-3 px-4 text-start">{{ 'aiOps.col.cache' | t }}</th>
                </tr>
              </thead>
              <tbody class="cc-table-body">
                @for (log of d.auditLogs; track log.id) {
                  <tr class="cc-table-row">
                    <td class="py-3 px-4 whitespace-nowrap">
                      <span class="cc-num text-xs cc-text-secondary" dir="ltr">{{ log.createdAt | date:'short' }}</span>
                    </td>
                    <td class="py-3 px-4 font-medium cc-text-primary">{{ log.featureName }}</td>
                    <td class="py-3 px-4"><span class="cc-num text-xs cc-text-secondary" dir="ltr">{{ log.modelName }}</span></td>
                    <td class="py-3 px-4"><span class="cc-num text-xs cc-text-muted" dir="ltr">{{ log.userId }}</span></td>
                    <td class="py-3 px-4 text-end">
                      <span class="cc-num text-xs cc-text-secondary" dir="ltr">
                        {{ log.inputTokens | number }} <span class="cc-text-muted">/</span> {{ log.outputTokens | number }}
                      </span>
                    </td>
                    <td class="py-3 px-4 text-end">
                      <span class="cc-num text-xs cc-text-primary font-medium" dir="ltr">\${{ log.estimatedCostUsd | number:'1.6-6' }}</span>
                    </td>
                    <td class="py-3 px-4 text-end">
                      <span
                        class="cc-num text-xs"
                        dir="ltr"
                        [class]="log.latencyMs < 150 ? 'cc-text-success' : log.latencyMs > 1500 ? 'cc-text-warning' : 'cc-text-secondary'">
                        {{ log.latencyMs }} ms
                      </span>
                    </td>
                    <td class="py-3 px-4">
                      @if (log.isCacheHit) {
                        <span class="px-2 py-0.5 rounded text-[11px] font-medium cc-badge-success">
                          {{ 'aiOps.hit' | t }}
                        </span>
                      } @else {
                        <span class="px-2 py-0.5 rounded text-[11px] cc-badge-neutral">
                          {{ 'aiOps.miss' | t }}
                        </span>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }
    </div>
  `
})
export class AiOpsDashboardComponent {
  readonly session = inject(SessionService);
  private readonly api = inject(CommerceApiService);

  readonly dashboard = signal<AiOpsDashboardDto | null>(null);

  constructor() {
    effect(() => {
      const rev = this.session.contextRevision();
      if (rev > 0) {
        void this.loadDashboard();
      }
    });
  }

  async loadDashboard(): Promise<void> {
    const data = await firstValueFrom(this.api.getAiOpsDashboard());
    this.dashboard.set(data);
  }
}

import { Component, effect, inject, signal } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { TranslatePipe } from '../../core/pipes/translate.pipe';
import { SafeMarkdownPipe } from '../../core/pipes/safe-markdown.pipe';
import { CommerceApiService } from '../../core/services/commerce-api.service';
import { SessionService } from '../../core/services/session.service';
import { AgentExecutionResultDto, PendingAgentActionDto } from '../../core/models/api.models';

@Component({
  selector: 'app-approval-queue',
  standalone: true,
  imports: [CommonModule, FormsModule, DatePipe, TranslatePipe, SafeMarkdownPipe],
  template: `
    <div class="space-y-6">
      <!-- Header -->
      <div class="flex flex-col md:flex-row md:items-center justify-between gap-3">
        <div>
          <h1 class="text-xl font-semibold cc-text-primary tracking-tight">{{ 'approvals.title' | t }}</h1>
          <p class="text-sm cc-text-secondary mt-1">{{ 'approvals.subtitle' | t }}</p>
        </div>

        <div class="inline-flex cc-segmented gap-1 self-start flex-wrap">
          @for (f of filters; track f) {
            <button
              type="button"
              (click)="setFilter(f)"
              class="px-3 py-1.5 text-xs font-medium cursor-pointer cc-segmented-btn"
              [class.cc-segmented-btn-active]="statusFilter() === f">
              {{ ('status.' + f) | t }}
            </button>
          }
        </div>
      </div>

      <!-- Phase 3 Stub Prompt Sandbox -->
      <div class="cc-card p-4 space-y-3">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <div class="text-xs cc-text-secondary">
            <span class="font-medium cc-text-primary">{{ 'approvals.sandboxLead' | t }}</span>
            {{ 'approvals.sandboxBody' | t }}
          </div>
          <span class="text-[11px] cc-num cc-text-muted" dir="ltr">POST /api/approvals/agent-prompt</span>
        </div>

        <form (ngSubmit)="runAgentPrompt()" class="flex flex-col sm:flex-row gap-2">
          <input
            type="text"
            [(ngModel)]="agentPrompt"
            name="agentPrompt"
            [placeholder]="'approvals.promptPlaceholder' | t"
            class="flex-1 cc-input px-3 py-2 text-sm" />
          <button
            type="submit"
            [disabled]="runningAgent() || !agentPrompt.trim()"
            class="px-4 py-2 cc-btn-primary text-xs cursor-pointer shrink-0">
            {{ runningAgent() ? ('approvals.runningBtn' | t) : ('approvals.invokeBtn' | t) }}
          </button>
        </form>

        @if (agentResult(); as ar) {
          <div class="cc-subsurface p-3.5 text-xs space-y-2.5">
            @if (ar.phaseNotice) {
              <div class="text-[11px] font-medium cc-text-muted" dir="auto">{{ ar.phaseNotice }}</div>
            }
            <div class="cc-text-primary text-sm leading-relaxed space-y-1.5" dir="auto" [innerHTML]="ar.agentResponse | safeMarkdown"></div>
            @if (ar.invokedToolsPlaceholder.length > 0) {
              <div class="flex flex-wrap gap-1.5 pt-2 border-t cc-divider">
                @for (tool of ar.invokedToolsPlaceholder; track tool) {
                  <span class="px-2 py-0.5 rounded cc-badge-neutral cc-num text-[11px]" dir="ltr">{{ tool }}</span>
                }
              </div>
            }
          </div>
        }
      </div>

      @if (session.activeRole() === 'Cashier') {
        <div class="rounded-lg cc-badge-warning px-4 py-3 text-xs">
          {{ 'approvals.cashierNotice' | t }}
        </div>
      }

      @if (errorBanner(); as err) {
        <div class="rounded-lg cc-badge-danger px-4 py-3 text-xs">
          {{ err }}
        </div>
      }

      <!-- Pending Agent Actions Cards -->
      <div class="grid grid-cols-1 lg:grid-cols-2 gap-5">
        @for (action of actions(); track action.id) {
          <div class="cc-card p-5 flex flex-col justify-between space-y-4">
            <div class="space-y-4">
              <div class="flex items-start justify-between gap-3">
                <div>
                  <span class="px-2 py-0.5 rounded text-xs cc-num font-medium cc-badge-neutral" dir="ltr">
                    {{ action.actionType }}
                  </span>
                  <p class="text-xs cc-text-muted mt-2 cc-num" dir="ltr">
                    {{ action.requestedByUserId }} · {{ action.createdAt | date:'short' }}
                  </p>
                </div>

                <span
                  class="px-2 py-0.5 rounded text-[11px] font-medium"
                  [class]="action.status === 'Pending'
                    ? 'cc-badge-warning'
                    : action.status === 'Approved'
                      ? 'cc-badge-success'
                      : 'cc-badge-danger'">
                  {{ ('status.' + action.status) | t }}
                </span>
              </div>

              <!-- AI Reasoning Summary -->
              <div class="rounded-md cc-chat-assistant p-3.5">
                <p class="text-[11px] font-medium uppercase tracking-wider cc-text-muted mb-1">{{ 'approvals.reasoningTitle' | t }}</p>
                <p class="text-sm cc-text-primary leading-relaxed" dir="auto">{{ action.reasoningSummary }}</p>
              </div>

              <!-- Payload Preview -->
              <div>
                <p class="text-[11px] font-medium uppercase tracking-wider cc-text-muted mb-1.5">{{ 'approvals.payloadTitle' | t }}</p>
                <pre class="cc-subsurface p-3 text-xs cc-num cc-text-primary overflow-x-auto text-start" dir="ltr">{{ formatJson(action.payloadJson) }}</pre>
              </div>
            </div>

            <!-- Review Controls or Audit Outcome -->
            @if (action.status === 'Pending') {
              <div class="pt-4 border-t cc-divider space-y-3">
                <input
                  type="text"
                  [(ngModel)]="reviewNotes[action.id]"
                  [disabled]="session.activeRole() === 'Cashier'"
                  [placeholder]="'approvals.notePlaceholder' | t"
                  class="w-full cc-input px-3 py-2 text-xs" />

                <div class="flex gap-2.5">
                  <button
                    type="button"
                    [disabled]="processingId() === action.id || session.activeRole() === 'Cashier'"
                    (click)="review(action.id, true)"
                    class="flex-1 py-2 px-4 cc-btn-primary text-xs cursor-pointer disabled:opacity-50 disabled:cursor-not-allowed">
                    {{ 'approvals.approveBtn' | t }}
                  </button>
                  <button
                    type="button"
                    [disabled]="processingId() === action.id || session.activeRole() === 'Cashier'"
                    (click)="review(action.id, false)"
                    class="flex-1 py-2 px-4 cc-btn-danger-outline text-xs cursor-pointer disabled:opacity-50 disabled:cursor-not-allowed">
                    {{ 'approvals.rejectBtn' | t }}
                  </button>
                </div>

                @if (session.activeRole() === 'Cashier') {
                  <p class="text-[11px] cc-text-muted">{{ 'approvals.requiresManagerRole' | t }}</p>
                }
              </div>
            } @else {
              <div class="pt-3 border-t cc-divider space-y-2 text-xs">
                @if (action.status === 'Approved' && action.executionSummary) {
                  <div class="rounded-md px-3 py-2 cc-badge-success cc-num text-[11px]" dir="auto">
                    <span class="font-medium">{{ 'approvals.executionReceipt' | t }}:</span>
                    {{ action.executionSummary }}
                  </div>
                } @else if (action.status === 'Rejected' && action.reviewNotes) {
                  <div class="rounded-md px-3 py-2 cc-badge-danger text-[11px]" dir="auto">
                    <span class="font-medium">{{ 'approvals.rejectionReason' | t }}:</span>
                    {{ action.reviewNotes }}
                  </div>
                }

                <div class="cc-text-muted flex items-center justify-between gap-2">
                  <span class="truncate">
                    {{ 'approvals.reviewedBy' | t }}
                    <strong class="cc-text-primary font-medium" dir="ltr">{{ action.reviewedByUserId }}</strong>
                    @if (action.status === 'Approved' && action.reviewNotes) {
                      — "{{ action.reviewNotes }}"
                    }
                  </span>
                  <span class="cc-num shrink-0" dir="ltr">{{ action.reviewedAt | date:'short' }}</span>
                </div>
              </div>
            }
          </div>
        }
      </div>
    </div>
  `
})
export class ApprovalQueueComponent {
  readonly session = inject(SessionService);
  private readonly api = inject(CommerceApiService);

  readonly filters = ['All', 'Pending', 'Approved', 'Rejected'];
  readonly statusFilter = signal<string>('All');
  readonly actions = signal<PendingAgentActionDto[]>([]);
  readonly processingId = signal<string | null>(null);
  readonly errorBanner = signal<string | null>(null);

  agentPrompt = 'Scan low stock SKUs in Cairo branch and prepare a contract-priced purchase order';
  readonly runningAgent = signal<boolean>(false);
  readonly agentResult = signal<AgentExecutionResultDto | null>(null);

  reviewNotes: Record<string, string> = {};

  constructor() {
    effect(() => {
      const rev = this.session.contextRevision();
      if (rev > 0) {
        this.errorBanner.set(null);
        this.agentResult.set(null);
        void this.loadActions();
      }
    });
  }

  setFilter(filter: string): void {
    this.statusFilter.set(filter);
    void this.loadActions();
  }

  async loadActions(): Promise<void> {
    const list = await firstValueFrom(this.api.getPendingActions(this.statusFilter()));
    this.actions.set(list);
  }

  async review(id: string, approve: boolean): Promise<void> {
    this.processingId.set(id);
    this.errorBanner.set(null);
    try {
      await firstValueFrom(this.api.reviewAction(id, approve, this.reviewNotes[id]));
      await this.loadActions();
    } catch (err: any) {
      this.errorBanner.set(err?.error?.detail ?? 'Action review failed.');
    } finally {
      this.processingId.set(null);
    }
  }

  async runAgentPrompt(): Promise<void> {
    if (!this.agentPrompt.trim()) return;
    this.runningAgent.set(true);
    this.errorBanner.set(null);
    try {
      const res = await firstValueFrom(this.api.executeAgentPrompt(this.agentPrompt));
      this.agentResult.set(res);
      // Auto-refresh Approval Queue so any newly queued Pending proposal appears immediately.
      await this.loadActions();
    } catch (err: any) {
      this.errorBanner.set(err?.error?.detail ?? 'Agent execution failed.');
    } finally {
      this.runningAgent.set(false);
    }
  }

  formatJson(raw: string): string {
    try {
      return JSON.stringify(JSON.parse(raw), null, 2);
    } catch {
      return raw;
    }
  }
}

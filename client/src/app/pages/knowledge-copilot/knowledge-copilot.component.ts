import { Component, OnDestroy, effect, inject, signal } from '@angular/core';
import { CommonModule, DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import * as signalR from '@microsoft/signalr';
import { TranslatePipe } from '../../core/pipes/translate.pipe';
import { CommerceApiService } from '../../core/services/commerce-api.service';
import { I18nService } from '../../core/services/i18n.service';
import { SessionService } from '../../core/services/session.service';
import {
  KnowledgeCitationDto,
  KnowledgeDocumentDto,
  KnowledgeSearchResponseDto,
} from '../../core/models/api.models';
import { environment } from '../../../environments/environment';

interface ChatMessage {
  role: 'user' | 'assistant';
  text: string;
  isStreaming?: boolean;
  citations?: KnowledgeCitationDto[];
  isStub?: boolean;
}

@Component({
  selector: 'app-knowledge-copilot',
  standalone: true,
  imports: [CommonModule, FormsModule, DatePipe, DecimalPipe, TranslatePipe],
  template: `
    <div class="space-y-6">
      <!-- Header -->
      <div class="flex flex-col md:flex-row md:items-center justify-between gap-3">
        <div>
          <h1 class="text-xl font-semibold cc-text-primary tracking-tight">
            {{ 'knowledge.title' | t }}
          </h1>
          <p class="text-sm cc-text-secondary mt-1">
            {{ 'knowledge.subtitle' | t }}
          </p>
        </div>
        <span class="self-start px-2.5 py-1 rounded-md text-xs font-medium cc-badge-neutral">
          {{ 'knowledge.phaseBadge' | t }}
        </span>
      </div>

      <!-- Subtle Phase 2 Strip -->
      <div class="cc-card px-4 py-3 flex items-start gap-3 text-xs cc-text-secondary">
        <span class="w-1.5 h-1.5 rounded-full bg-zinc-400 shrink-0 mt-1.5"></span>
        <p class="leading-relaxed">
          <span class="font-medium cc-text-primary">{{ 'knowledge.noticeLead' | t }}</span>
          {{ 'knowledge.noticeBody' | t }}
        </p>
      </div>

      <div class="grid grid-cols-1 xl:grid-cols-12 gap-6 items-start">
        <!-- START: DOCUMENTS TABLE + UPLOAD -->
        <div class="xl:col-span-5 space-y-5">
          <!-- Upload Card -->
          <div class="cc-card p-4 space-y-3.5">
            <h2 class="text-sm font-semibold cc-text-primary">{{ 'knowledge.uploadTitle' | t }}</h2>

            @if (session.activeRole() === 'Cashier') {
              <div class="cc-subsurface p-3 text-xs cc-text-secondary leading-relaxed">
                {{ 'knowledge.cashierNotice' | t }}
              </div>
            } @else {
              <div class="space-y-3">
                <input
                  type="text"
                  [(ngModel)]="uploadTitle"
                  [placeholder]="'knowledge.docTitlePlaceholder' | t"
                  class="w-full cc-input px-3 py-2 text-xs"
                />

                <div class="grid grid-cols-2 gap-2">
                  <select
                    [(ngModel)]="uploadDocType"
                    class="cc-input px-3 py-2 text-xs"
                  >
                    <option value="Policy">{{ 'docType.Policy' | t }}</option>
                    <option value="Contract">{{ 'docType.Contract' | t }}</option>
                    <option value="Catalog">{{ 'docType.Catalog' | t }}</option>
                  </select>

                  <select
                    [(ngModel)]="uploadBranchId"
                    class="cc-input px-3 py-2 text-xs"
                  >
                    <option value="">{{ 'knowledge.allBranches' | t }}</option>
                    @for (b of session.activeTenant()?.branches ?? []; track b.id) {
                      <option [value]="b.id">{{ b.name }}</option>
                    }
                  </select>
                </div>

                <input
                  type="file"
                  accept=".pdf,.docx,.txt,.md"
                  (change)="onFileSelected($event)"
                  class="block w-full text-xs cc-text-secondary file:me-3 file:py-1.5 file:px-3 file:rounded-md file:border file:border-zinc-400/30 file:bg-transparent file:text-current file:cursor-pointer"
                />

                <button
                  type="button"
                  [disabled]="uploading() || !uploadTitle.trim()"
                  (click)="uploadDocument()"
                  class="w-full py-2 px-4 cc-btn-primary text-xs cursor-pointer"
                >
                  {{ uploading() ? ('knowledge.uploadingBtn' | t) : ('knowledge.uploadBtn' | t) }}
                </button>
              </div>
            }
          </div>

          <!-- Knowledge Documents List -->
          <div class="cc-card overflow-hidden">
            <div class="px-4 py-3 border-b cc-divider flex items-center justify-between">
              <h2 class="text-sm font-medium cc-text-primary">{{ 'knowledge.repoTitle' | t }}</h2>
              <span class="text-xs cc-text-muted">{{ 'knowledge.filesCount' | t:{ count: documents().length } }}</span>
            </div>
            <div class="divide-y cc-divider max-h-[420px] overflow-y-auto">
              @for (doc of documents(); track doc.id) {
                <div class="py-3 px-4 cc-table-row flex items-start justify-between gap-3">
                  <div class="min-w-0">
                    <p class="text-sm font-medium cc-text-primary truncate">{{ doc.title }}</p>
                    <p class="text-xs cc-num cc-text-muted truncate mt-0.5" dir="ltr">{{ doc.fileName }}</p>
                    <div class="flex items-center gap-2 mt-1.5 flex-wrap">
                      <span class="px-1.5 py-0.5 rounded cc-badge-neutral text-[11px]">{{
                        ('docType.' + doc.documentType) | t
                      }}</span>
                      <span class="text-[11px] cc-text-muted">{{
                        doc.branchName ?? ('knowledge.globalTenant' | t)
                      }}</span>
                      <span class="text-[11px] cc-num cc-text-muted" dir="ltr"
                        >· {{ doc.uploadedAt | date: 'shortDate' }}</span
                      >
                    </div>
                  </div>
                  <span
                    class="shrink-0 px-2 py-0.5 rounded text-[11px] font-medium"
                    [class]="doc.isIndexed ? 'cc-badge-success' : 'cc-badge-warning'"
                  >
                    {{ doc.isIndexed ? ('knowledge.indexed' | t) : ('knowledge.pendingIndex' | t) }}
                  </span>
                </div>
              }
            </div>
          </div>
        </div>

        <!-- END: STREAMING CHAT UI WITH CITATION CHIPS -->
        <div class="xl:col-span-7 cc-card flex flex-col h-[640px]">
          <div class="px-4 py-3 border-b cc-divider flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 class="text-sm font-semibold cc-text-primary">
                {{ 'knowledge.copilotTitle' | t }}
              </h2>
              <p class="text-[11px] cc-text-muted cc-num mt-0.5" dir="ltr">
                SignalR · /hubs/copilot
              </p>
            </div>
            <select
              [(ngModel)]="chatBranchId"
              class="cc-input px-2.5 py-1.5 text-xs"
            >
              <option value="">{{ 'knowledge.scopeAllBranches' | t }}</option>
              @for (b of session.activeTenant()?.branches ?? []; track b.id) {
                <option [value]="b.id">{{ 'knowledge.scopeBranchPrefix' | t }} {{ b.name }}</option>
              }
            </select>
          </div>

          <!-- Messages Feed -->
          <div class="flex-1 overflow-y-auto p-5 space-y-4">
            @for (msg of messages(); track $index) {
              <div class="flex" [class]="msg.role === 'user' ? 'justify-end' : 'justify-start'">
                <div
                  [class]="
                    msg.role === 'user'
                      ? 'max-w-[82%] rounded-lg px-3.5 py-2.5 text-sm cc-chat-user'
                      : 'w-full max-w-[92%] rounded-lg px-4 py-3.5 text-sm cc-chat-assistant space-y-3'
                  "
                >
                  <p class="leading-relaxed whitespace-pre-line" dir="auto">
                    {{ msg.text }}
                    @if (msg.isStreaming) {
                      <span
                        class="inline-block w-1.5 h-4 bg-current opacity-60 ms-1 animate-pulse align-middle"
                      ></span>
                    }
                  </p>

                  <!-- Compact Citation Chips -->
                  @if (msg.citations && msg.citations.length > 0 && !msg.isStreaming) {
                    <div class="pt-3 border-t cc-divider space-y-2">
                      <p class="text-[11px] font-medium uppercase tracking-wider cc-text-muted">
                        {{ 'knowledge.citationsTitle' | t }}
                      </p>
                      <div class="grid grid-cols-1 gap-2">
                        @for (c of msg.citations; track c.fileName) {
                          <div class="cc-card px-3 py-2 text-xs space-y-1">
                            <div class="flex items-center justify-between gap-2">
                              <span class="font-medium cc-text-primary flex items-center gap-2 min-w-0">
                                <span class="px-1.5 py-0.5 rounded cc-badge-neutral text-[10px] shrink-0">{{
                                  ('docType.' + c.documentType) | t
                                }}</span>
                                <span class="truncate">{{ c.documentTitle }}</span>
                              </span>
                              <span class="cc-num text-[11px] cc-text-success font-medium shrink-0" dir="ltr">
                                {{ c.relevanceScore * 100 | number: '1.0-0' }}%
                              </span>
                            </div>
                            <p class="cc-text-secondary leading-relaxed" dir="auto">"{{ c.snippet }}"</p>
                          </div>
                        }
                      </div>
                    </div>
                  }
                </div>
              </div>
            }
          </div>

          <!-- Quick Prompts & Input -->
          <div class="p-3.5 border-t cc-divider space-y-2.5 rounded-b-lg">
            <div class="flex flex-wrap gap-1.5">
              @for (presetKey of ['knowledge.preset1', 'knowledge.preset2', 'knowledge.preset3']; track presetKey) {
                <button
                  type="button"
                  (click)="askPreset(i18n.t(presetKey))"
                  class="px-2.5 py-1 cc-btn-secondary text-[11px] cursor-pointer"
                >
                  {{ presetKey | t }}
                </button>
              }
            </div>
            <form (ngSubmit)="sendQuestion()" class="flex gap-2">
              <input
                type="text"
                [(ngModel)]="questionInput"
                name="questionInput"
                [placeholder]="'knowledge.askPlaceholder' | t"
                class="flex-1 cc-input px-3 py-2 text-sm"
              />
              <button
                type="submit"
                [disabled]="asking() || !questionInput.trim()"
                class="px-4 py-2 cc-btn-primary text-xs cursor-pointer shrink-0"
              >
                {{ asking() ? ('knowledge.streamingBtn' | t) : ('knowledge.sendBtn' | t) }}
              </button>
            </form>
          </div>
        </div>
      </div>
    </div>
  `,
})
export class KnowledgeCopilotComponent implements OnDestroy {
  readonly session = inject(SessionService);
  readonly i18n = inject(I18nService);
  private readonly api = inject(CommerceApiService);

  readonly documents = signal<KnowledgeDocumentDto[]>([]);
  readonly uploading = signal<boolean>(false);
  readonly asking = signal<boolean>(false);

  uploadTitle = '';
  uploadDocType = 'Policy';
  uploadBranchId = '';
  uploadFile: File | null = null;

  chatBranchId = '';
  questionInput = '';

  readonly starterQuestions = [
    'What is our return window and seal policy?',
    'How are supplier invoice price discrepancies handled?',
    'Summarize active supplier payment terms & SLAs',
  ];

  readonly messages = signal<ChatMessage[]>([
    {
      role: 'assistant',
      text: 'Welcome to the CommerceCore.AI Policy & Contract Copilot. Ask any question to query tenant-scoped documents indexed in Qdrant with verified citations.',
    },
  ]);

  constructor() {
    effect(() => {
      const rev = this.session.contextRevision();
      if (rev > 0) {
        this.chatBranchId = '';
        void this.resetHubConnection();
        void this.loadDocuments();
      }
    });
  }

  async loadDocuments(): Promise<void> {
    const docs = await firstValueFrom(this.api.getKnowledgeDocuments());
    this.documents.set(docs);
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.uploadFile = input.files?.[0] ?? null;
  }

  async uploadDocument(): Promise<void> {
    if (!this.uploadTitle.trim()) return;
    this.uploading.set(true);
    try {
      await firstValueFrom(
        this.api.uploadKnowledgeDocument(
          this.uploadTitle,
          this.uploadDocType,
          this.uploadBranchId || null,
          this.uploadFile,
        ),
      );
      this.uploadTitle = '';
      this.uploadFile = null;
      await this.loadDocuments();
    } finally {
      this.uploading.set(false);
    }
  }

  askPreset(preset: string): void {
    this.questionInput = preset;
    void this.sendQuestion();
  }

  private hubConnection: signalR.HubConnection | null = null;
  private readonly hubUrl = `${environment.apiBaseUrl}/hubs/copilot`;

  private async resetHubConnection(): Promise<void> {
    if (!this.hubConnection) return;
    const conn = this.hubConnection;
    this.hubConnection = null;
    try {
      await conn.stop();
    } catch {
      // Ignore disconnect errors during tenant/role context switch
    }
  }

  private async ensureHubConnected(): Promise<signalR.HubConnection> {
    if (!this.hubConnection) {
      this.hubConnection = new signalR.HubConnectionBuilder()
        .withUrl(this.hubUrl, {
          accessTokenFactory: () => this.session.accessToken() ?? '',
        })
        .withAutomaticReconnect()
        .build();

      // 1. استقبال كل قطعة نص (Token) لحظياً وإضافتها لآخر رسالة
      this.hubConnection.on('CopilotToken', (token: string) => {
        this.messages.update((list) => {
          const updated = [...list];
          const last = updated[updated.length - 1];
          if (last && last.role === 'assistant') {
            updated[updated.length - 1] = {
              ...last,
              text: last.text + token,
            };
          }
          return updated;
        });
      });

      // 2. لما الموديل يخلص كلامه: قفل الـ streaming indicator واعرض الـ Citations
      this.hubConnection.on('CopilotComplete', (result: KnowledgeSearchResponseDto) => {
        this.messages.update((list) => {
          const updated = [...list];
          const last = updated[updated.length - 1];
          if (last && last.role === 'assistant') {
            updated[updated.length - 1] = {
              ...last,
              text: result.synthesizedAnswer ?? last.text,
              citations: result.citations,
              isStub: result.isStubResult,
              isStreaming: false,
            };
          }
          return updated;
        });
        this.asking.set(false);
      });

      this.hubConnection.onclose(() => {
        if (this.asking()) {
          this.asking.set(false);
        }
      });
    }

    if (this.hubConnection.state === signalR.HubConnectionState.Disconnected) {
      await this.hubConnection.start();
    }

    return this.hubConnection;
  }

  async sendQuestion(): Promise<void> {
    const q = this.questionInput.trim();
    const tenantId = this.session.activeTenant()?.id;
    if (!q || !tenantId || this.asking()) return;

    this.questionInput = '';
    this.asking.set(true);

    // نضيف رسالة المستخدم + فقاعة فاضية للمساعد عشان التوكنز تنزل فيها لايف
    this.messages.update((m) => [
      ...m,
      { role: 'user', text: q },
      { role: 'assistant', text: '', isStreaming: true, isStub: false },
    ]);

    try {
      const hub = await this.ensureHubConnected();
      await hub.invoke('StreamCopilotQuery', q, this.chatBranchId || null);
    } catch (err) {
      console.error('SignalR Copilot error:', err);
      this.messages.update((list) => {
        const updated = [...list];
        updated[updated.length - 1] = {
          ...updated[updated.length - 1],
          text: 'Connection error while streaming from CopilotHub. Check Console/Network.',
          isStreaming: false,
        };
        return updated;
      });
      this.asking.set(false);
    }
  }

  ngOnDestroy(): void {
    void this.hubConnection?.stop();
  }
}

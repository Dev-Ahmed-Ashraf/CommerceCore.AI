import { Component, effect, inject, signal } from '@angular/core';
import { CommonModule, DecimalPipe, JsonPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { TranslatePipe } from '../../core/pipes/translate.pipe';
import { CommerceApiService } from '../../core/services/commerce-api.service';
import { SessionService } from '../../core/services/session.service';
import {
  EnrichedOrderDraftResultDto,
  InvoiceIntakeAnalysisResultDto,
  SupplierDto
} from '../../core/models/api.models';

@Component({
  selector: 'app-smart-intake',
  standalone: true,
  imports: [CommonModule, FormsModule, DecimalPipe, JsonPipe, TranslatePipe],
  template: `
    <div class="space-y-6">
      <!-- Header -->
      <div class="flex flex-col md:flex-row md:items-center justify-between gap-3">
        <div>
          <h1 class="text-xl font-semibold cc-text-primary tracking-tight">{{ 'intake.title' | t }}</h1>
          <p class="text-sm cc-text-secondary mt-1">{{ 'intake.subtitle' | t }}</p>
        </div>
        <span class="self-start px-2.5 py-1 rounded-md text-xs font-medium cc-badge-warning">
          {{ 'intake.phaseBadge' | t }}
        </span>
      </div>

      <!-- Subtle Architecture Status Strip -->
      <div class="cc-card px-4 py-3 flex items-start gap-3 text-xs cc-text-secondary">
        <span class="w-1.5 h-1.5 rounded-full bg-amber-500 shrink-0 mt-1.5"></span>
        <p class="leading-relaxed">
          <span class="cc-text-primary font-medium">{{ 'intake.noticeLead' | t }}</span>
          {{ 'intake.noticeBody' | t }}
        </p>
      </div>

      @if (errorMessage(); as err) {
        <div class="rounded-lg cc-badge-danger px-4 py-3 text-xs">
          {{ err }}
        </div>
      }

      @if (duplicateInvoiceNotice(); as dup) {
        <div class="cc-card px-4 py-3 border border-amber-500/40 bg-amber-500/10 space-y-1.5 text-xs">
          <div class="flex items-center gap-2">
            <span class="px-2 py-0.5 rounded text-[11px] font-medium cc-badge-warning">409</span>
            <span class="font-semibold cc-text-primary">{{ 'intake.duplicateTitle' | t }}</span>
          </div>
          <p class="cc-text-secondary leading-relaxed">{{ dup.message }}</p>
          @if (dup.existingInvoiceId) {
            <p class="cc-text-muted">
              {{ 'intake.duplicateExistingId' | t }}
              <span class="cc-num cc-text-primary font-medium" dir="ltr">{{ dup.existingInvoiceId }}</span>
            </p>
          }
        </div>
      }

      <!-- 2-Column Split Layout -->
      <div class="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
        <!-- START PANEL: RAW INPUT SOURCES -->
        <div class="lg:col-span-5 space-y-5">
          <!-- 1. Supplier Invoice Upload -->
          <div class="cc-card p-5 space-y-4">
            <div class="flex items-center justify-between gap-2 border-b cc-divider pb-3">
              <h2 class="text-sm font-semibold cc-text-primary">{{ 'intake.invoiceCardTitle' | t }}</h2>
              <span class="text-[11px] cc-num cc-text-muted" dir="ltr">POST /api/intake/invoice</span>
            </div>

            <div class="space-y-3.5">
              <div>
                <label class="block text-xs font-medium cc-text-secondary mb-1.5">{{ 'intake.supplierContextLabel' | t }}</label>
                <select
                  [(ngModel)]="selectedSupplierId"
                  class="w-full cc-input px-3 py-2 text-xs">
                  <option value="">{{ 'intake.autoDetectSupplier' | t }}</option>
                  @for (s of suppliers(); track s.id) {
                    <option [value]="s.id">{{ s.name }} ({{ 'explorer.netDays' | t:{ days: s.paymentTermsDays } }})</option>
                  }
                </select>
              </div>

              <label class="block cc-dropzone p-5 text-center cursor-pointer">
                <input type="file" accept=".pdf,image/*" class="hidden" (change)="onFileSelected($event)" />
                <div class="text-xs font-medium cc-text-primary">
                  {{ selectedFile ? selectedFile.name : ('intake.dropzonePrompt' | t) }}
                </div>
                <p class="text-[11px] cc-text-muted mt-1">{{ 'intake.dropzoneHint' | t }}</p>
              </label>

              <button
                type="button"
                [disabled]="processingInvoice()"
                (click)="submitInvoice()"
                class="w-full py-2 px-4 cc-btn-primary text-xs cursor-pointer">
                {{ processingInvoice() ? ('intake.analyzingInvoice' | t) : ('intake.analyzeInvoiceBtn' | t) }}
              </button>
            </div>
          </div>

          <!-- 2. WhatsApp / Unstructured Order Message -->
          <div class="cc-card p-5 space-y-4">
            <div class="flex items-center justify-between gap-2 border-b cc-divider pb-3">
              <h2 class="text-sm font-semibold cc-text-primary">{{ 'intake.whatsappCardTitle' | t }}</h2>
              <span class="text-[11px] cc-num cc-text-muted" dir="ltr">POST /api/intake/whatsapp-order</span>
            </div>

            <div class="flex flex-wrap gap-2">
              <button
                type="button"
                (click)="loadSampleMessage('ar')"
                class="px-2.5 py-1 cc-btn-secondary text-xs cursor-pointer">
                {{ 'intake.sampleArabic' | t }}
              </button>
              <button
                type="button"
                (click)="loadSampleMessage('en')"
                class="px-2.5 py-1 cc-btn-secondary text-xs cursor-pointer">
                {{ 'intake.sampleEnglish' | t }}
              </button>
            </div>

            <textarea
              [(ngModel)]="whatsAppMessage"
              rows="4"
              [placeholder]="'intake.whatsappPlaceholder' | t"
              class="w-full cc-input p-3 text-sm leading-relaxed"></textarea>

            <button
              type="button"
              [disabled]="processingOrder() || !whatsAppMessage.trim()"
              (click)="submitWhatsAppOrder()"
              class="w-full py-2 px-4 cc-btn-secondary text-xs cursor-pointer">
              {{ processingOrder() ? ('intake.parsingOrder' | t) : ('intake.parseOrderBtn' | t) }}
            </button>
          </div>
        </div>

        <!-- END PANEL: STRUCTURED FINANCIAL OUTPUT -->
        <div class="lg:col-span-7 space-y-5">
          @if (invoiceResult(); as inv) {
            <div class="cc-card overflow-hidden">
              <div class="p-5 border-b cc-divider flex flex-wrap items-start justify-between gap-4">
                <div>
                  <div class="flex items-center gap-2.5 flex-wrap">
                    <h2 class="text-base font-semibold cc-num cc-text-primary" dir="ltr">{{ inv.invoiceNumber }}</h2>
                    <span
                      class="px-2 py-0.5 rounded text-[11px] font-medium"
                      [class]="inv.status === 'DiscrepancyFound' ? 'cc-badge-danger' : 'cc-badge-success'">
                      {{ ('status.' + inv.status) | t }}
                    </span>
                  </div>
                  <p class="text-xs cc-text-secondary mt-1">
                    {{ 'intake.supplierLabel' | t }} <span class="cc-text-primary font-medium">{{ inv.supplierName }}</span>
                  </p>
                </div>

                <div class="flex gap-6 text-end flex-wrap">
                  <div>
                    <p class="text-[11px] uppercase tracking-wider cc-text-muted">{{ 'intake.kpi.billed' | t }}</p>
                    <p class="cc-num text-sm font-medium cc-text-primary mt-0.5" dir="ltr">{{ inv.totalBilledAmount | number:'1.2-2' }} {{ inv.currency }}</p>
                  </div>
                  <div>
                    <p class="text-[11px] uppercase tracking-wider cc-text-muted">{{ 'intake.kpi.contract' | t }}</p>
                    <p class="cc-num text-sm font-medium cc-text-primary mt-0.5" dir="ltr">{{ inv.totalAgreedAmount | number:'1.2-2' }} {{ inv.currency }}</p>
                  </div>
                  <div>
                    <p class="text-[11px] uppercase tracking-wider cc-text-muted">{{ 'intake.kpi.variance' | t }}</p>
                    <p
                      class="cc-num text-sm font-semibold mt-0.5"
                      dir="ltr"
                      [class]="inv.totalDiscrepancyAmount > 0 ? 'cc-text-danger' : 'cc-text-success'">
                      {{ inv.totalDiscrepancyAmount > 0 ? '+' : '' }}{{ inv.totalDiscrepancyAmount | number:'1.2-2' }} {{ inv.currency }}
                    </p>
                  </div>
                </div>
              </div>

              <!-- Price Discrepancy Table -->
              <div class="overflow-x-auto">
                <table class="w-full text-start text-xs border-collapse">
                  <thead>
                    <tr class="cc-table-head uppercase tracking-wider text-[11px] font-medium">
                      <th class="py-3 px-4 text-start">{{ 'intake.col.skuItem' | t }}</th>
                      <th class="py-3 px-4 text-end">{{ 'explorer.col.qty' | t }}</th>
                      <th class="py-3 px-4 text-end">{{ 'intake.col.billedUnit' | t }}</th>
                      <th class="py-3 px-4 text-end">{{ 'intake.col.agreedUnit' | t }}</th>
                      <th class="py-3 px-4 text-end">{{ 'intake.col.discrepancy' | t }}</th>
                      <th class="py-3 px-4 text-start">{{ 'intake.col.verdict' | t }}</th>
                    </tr>
                  </thead>
                  <tbody class="cc-table-body">
                    @for (line of inv.lines; track line.sku) {
                      <tr class="cc-table-row">
                        <td class="py-3 px-4">
                          <div class="cc-num font-medium cc-text-primary" dir="ltr">{{ line.sku }}</div>
                          <div class="cc-text-secondary mt-0.5">{{ line.description }}</div>
                        </td>
                        <td class="py-3 px-4 text-end"><span class="cc-num cc-text-secondary" dir="ltr">{{ line.quantity }}</span></td>
                        <td class="py-3 px-4 text-end"><span class="cc-num cc-text-primary" dir="ltr">{{ line.billedUnitPrice | number:'1.2-2' }}</span></td>
                        <td class="py-3 px-4 text-end">
                          <span class="cc-num cc-text-secondary" dir="ltr">
                            {{ line.agreedUnitPrice !== null ? (line.agreedUnitPrice | number:'1.2-2') : '—' }}
                          </span>
                        </td>
                        <td class="py-3 px-4 text-end">
                          <span
                            class="cc-num font-semibold"
                            dir="ltr"
                            [class]="line.lineDiscrepancyAmount > 0 ? 'cc-text-danger' : 'cc-text-success'">
                            {{ line.lineDiscrepancyAmount > 0 ? '+' : '' }}{{ line.lineDiscrepancyAmount | number:'1.2-2' }}
                          </span>
                        </td>
                        <td class="py-3 px-4">
                          <span
                            class="inline-block px-2 py-0.5 rounded text-[11px] font-medium"
                            [class]="line.hasDiscrepancy ? 'cc-badge-danger' : 'cc-badge-success'">
                            {{ line.matchStatus }}
                          </span>
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>

              <!-- Raw Extracted JSON Preview -->
              <div class="p-4 border-t cc-divider">
                <details class="text-xs">
                  <summary class="cursor-pointer font-medium cc-text-secondary select-none">
                    {{ 'intake.inspectInvoiceJson' | t }}
                  </summary>
                  <pre class="mt-3 p-3 cc-subsurface text-[11px] cc-text-primary overflow-x-auto text-start" dir="ltr">{{ inv.lines | json }}</pre>
                </details>
              </div>
            </div>
          }

          @if (orderResult(); as ord) {
            <div class="cc-card overflow-hidden">
              <div class="p-5 border-b cc-divider flex flex-wrap items-center justify-between gap-3">
                <div>
                  <h2 class="text-base font-semibold cc-text-primary">{{ 'intake.parsedOrderTitle' | t }}</h2>
                  <p class="text-xs cc-text-secondary mt-1">
                    {{ 'intake.customerLabel' | t }} <span class="cc-text-primary font-medium">{{ ord.customerName }}</span> ·
                    {{ 'intake.languageLabel' | t }} <span class="cc-text-primary">{{ ord.detectedLanguage }}</span>
                  </p>
                </div>
                <div class="text-end">
                  <p class="text-[11px] uppercase tracking-wider cc-text-muted">{{ 'intake.estimatedTotal' | t }}</p>
                  <p class="text-base cc-num font-semibold cc-text-primary mt-0.5" dir="ltr">{{ ord.estimatedTotalAmount | number:'1.2-2' }} {{ ord.currency }}</p>
                </div>
              </div>

              <div class="overflow-x-auto">
                <table class="w-full text-start text-xs border-collapse">
                  <thead>
                    <tr class="cc-table-head uppercase tracking-wider text-[11px] font-medium">
                      <th class="py-3 px-4 text-start">{{ 'intake.col.matchedSku' | t }}</th>
                      <th class="py-3 px-4 text-start">{{ 'intake.col.catalogProduct' | t }}</th>
                      <th class="py-3 px-4 text-end">{{ 'explorer.col.qty' | t }}</th>
                      <th class="py-3 px-4 text-end">{{ 'explorer.col.unitPrice' | t }}</th>
                      <th class="py-3 px-4 text-end">{{ 'explorer.col.lineTotal' | t }}</th>
                      <th class="py-3 px-4 text-start">{{ 'intake.col.availability' | t }}</th>
                    </tr>
                  </thead>
                  <tbody class="cc-table-body">
                    @for (line of ord.lines; track line.sku) {
                      <tr class="cc-table-row">
                        <td class="py-3 px-4"><span class="cc-num font-medium cc-text-primary" dir="ltr">{{ line.sku }}</span></td>
                        <td class="py-3 px-4">
                          <div class="cc-text-primary font-medium">{{ line.matchedProductName }}</div>
                          <div class="text-[11px] cc-text-muted mt-0.5">"{{ line.requestedItemText }}"</div>
                        </td>
                        <td class="py-3 px-4 text-end"><span class="cc-num cc-text-secondary" dir="ltr">{{ line.quantity }}</span></td>
                        <td class="py-3 px-4 text-end"><span class="cc-num cc-text-secondary" dir="ltr">{{ line.unitPrice | number:'1.2-2' }}</span></td>
                        <td class="py-3 px-4 text-end"><span class="cc-num font-medium cc-text-primary" dir="ltr">{{ line.lineTotal | number:'1.2-2' }}</span></td>
                        <td class="py-3 px-4">
                          <span
                            class="px-2 py-0.5 rounded text-[11px] font-medium"
                            [class]="line.isInStock ? 'cc-badge-success' : 'cc-badge-danger'">
                            {{ 'intake.inStockCount' | t:{ count: line.availableStock } }}
                          </span>
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>

              <div class="p-4 border-t cc-divider">
                <details class="text-xs">
                  <summary class="cursor-pointer font-medium cc-text-secondary select-none">
                    {{ 'intake.inspectOrderJson' | t }}
                  </summary>
                  <pre class="mt-3 p-3 cc-subsurface text-[11px] cc-text-primary overflow-x-auto text-start" dir="ltr">{{ ord | json }}</pre>
                </details>
              </div>
            </div>
          }

          @if (!invoiceResult() && !orderResult()) {
            <div class="cc-card p-12 text-center space-y-2">
              <p class="text-sm font-medium cc-text-primary">{{ 'intake.emptyTitle' | t }}</p>
              <p class="text-xs cc-text-muted max-w-md mx-auto leading-relaxed">
                {{ 'intake.emptyBody' | t }}
              </p>
            </div>
          }
        </div>
      </div>
    </div>
  `
})
export class SmartIntakeComponent {
  readonly session = inject(SessionService);
  private readonly api = inject(CommerceApiService);

  readonly suppliers = signal<SupplierDto[]>([]);
  readonly invoiceResult = signal<InvoiceIntakeAnalysisResultDto | null>(null);
  readonly orderResult = signal<EnrichedOrderDraftResultDto | null>(null);
  readonly processingInvoice = signal<boolean>(false);
  readonly processingOrder = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);
  readonly duplicateInvoiceNotice = signal<{
    message: string;
    existingInvoiceId?: string;
    invoiceNumber?: string;
  } | null>(null);

  selectedSupplierId = '';
  selectedFile: File | null = null;
  whatsAppMessage =
    'سلام عليكم، محتاجين طلبية عاجلة لفرع العاشر: ١٢ محبس هيدروليك SKU-1001-PRO و ٢٠ كرتونة استرتش تغليف SKU-1008-PRO و ٥ وحدات سيمنز SKU-1042-PRO';

  constructor() {
    effect(() => {
      const rev = this.session.contextRevision();
      if (rev > 0) {
        this.invoiceResult.set(null);
        this.orderResult.set(null);
        this.errorMessage.set(null);
        this.duplicateInvoiceNotice.set(null);
        this.selectedSupplierId = '';
        void this.loadSuppliers();
      }
    });
  }

  async loadSuppliers(): Promise<void> {
    const explorer = await firstValueFrom(this.api.getSuppliersExplorer());
    this.suppliers.set(explorer.suppliers);
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.selectedFile = input.files?.[0] ?? null;
  }

  loadSampleMessage(lang: 'ar' | 'en'): void {
    if (lang === 'ar') {
      this.whatsAppMessage =
        'سلام عليكم، محتاجين طلبية عاجلة لفرع العاشر: ١٢ محبس هيدروليك SKU-1001-PRO و ٢٠ كرتونة استرتش تغليف SKU-1008-PRO و ٥ وحدات سيمنز SKU-1042-PRO';
    } else {
      this.whatsAppMessage =
        'Hi team, please book a WhatsApp order for Mostafa: 2x LG UltraGear 27 QHD Monitor (CT-MON-27Q) and 1x Samsung 990 PRO 2TB SSD (CT-SSD-2TB).';
    }
  }

  async submitInvoice(): Promise<void> {
    this.processingInvoice.set(true);
    this.errorMessage.set(null);
    this.duplicateInvoiceNotice.set(null);
    try {
      const res = await firstValueFrom(
        this.api.analyzeInvoice(this.selectedFile, this.selectedSupplierId || undefined)
      );
      this.invoiceResult.set(res);
    } catch (err: any) {
      if (err?.status === 409) {
        this.duplicateInvoiceNotice.set({
          message: err?.error?.detail ?? err?.error?.title ?? 'Duplicate supplier invoice detected.',
          existingInvoiceId: err?.error?.existingInvoiceId,
          invoiceNumber: err?.error?.invoiceNumber
        });
      } else {
        this.errorMessage.set(
          err?.error?.detail ?? err?.error?.title ?? err?.message ?? 'Failed to analyze supplier invoice.'
        );
      }
    } finally {
      this.processingInvoice.set(false);
    }
  }

  async submitWhatsAppOrder(): Promise<void> {
    this.processingOrder.set(true);
    this.errorMessage.set(null);
    this.duplicateInvoiceNotice.set(null);
    try {
      const res = await firstValueFrom(this.api.parseWhatsAppOrder(this.whatsAppMessage));
      this.orderResult.set(res);
    } catch (err: any) {
      this.errorMessage.set(err?.error?.detail ?? 'Failed to parse order message.');
    } finally {
      this.processingOrder.set(false);
    }
  }
}

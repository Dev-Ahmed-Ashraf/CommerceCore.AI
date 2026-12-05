import { Component, computed, effect, inject, signal } from '@angular/core';
import { CommonModule, DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { TranslatePipe } from '../../core/pipes/translate.pipe';
import { CommerceApiService } from '../../core/services/commerce-api.service';
import { SessionService } from '../../core/services/session.service';
import {
  OrderDto,
  ProductStockSummaryDto,
  SuppliersExplorerDto
} from '../../core/models/api.models';

type ExplorerTab = 'products' | 'suppliers' | 'orders';

@Component({
  selector: 'app-business-explorer',
  standalone: true,
  imports: [CommonModule, FormsModule, DecimalPipe, DatePipe, TranslatePipe],
  template: `
    <div class="space-y-6">
      <!-- Header -->
      <div class="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
        <div>
          <h1 class="text-xl font-semibold cc-text-primary tracking-tight">{{ 'explorer.title' | t }}</h1>
          <p class="text-sm cc-text-secondary mt-1">
            {{ 'explorer.subtitle' | t }}
            <span class="cc-text-primary font-medium">{{ session.activeTenant()?.name }}</span>
          </p>
        </div>

        <!-- Tabs -->
        <div class="inline-flex cc-segmented gap-1 self-start flex-wrap">
          <button
            type="button"
            (click)="activeTab.set('products')"
            class="px-3 py-1.5 text-xs font-medium cursor-pointer flex items-center gap-2 cc-segmented-btn"
            [class.cc-segmented-btn-active]="activeTab() === 'products'">
            <span>{{ 'explorer.tab.products' | t }}</span>
            <span class="cc-num text-[11px] opacity-75" dir="ltr">{{ products().length }}</span>
          </button>
          <button
            type="button"
            (click)="activeTab.set('suppliers')"
            class="px-3 py-1.5 text-xs font-medium cursor-pointer flex items-center gap-2 cc-segmented-btn"
            [class.cc-segmented-btn-active]="activeTab() === 'suppliers'">
            <span>{{ 'explorer.tab.suppliers' | t }}</span>
            <span class="cc-num text-[11px] opacity-75" dir="ltr">{{ suppliersData()?.priceAgreements?.length ?? 0 }}</span>
          </button>
          <button
            type="button"
            (click)="activeTab.set('orders')"
            class="px-3 py-1.5 text-xs font-medium cursor-pointer flex items-center gap-2 cc-segmented-btn"
            [class.cc-segmented-btn-active]="activeTab() === 'orders'">
            <span>{{ 'explorer.tab.orders' | t }}</span>
            <span class="cc-num text-[11px] opacity-75" dir="ltr">{{ orders().length }}</span>
          </button>
        </div>
      </div>

      <!-- Summary Strip -->
      <div class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <div class="cc-card p-4">
          <p class="text-xs cc-text-secondary font-medium">{{ 'explorer.kpi.skus' | t }}</p>
          <p class="text-2xl font-semibold tracking-tight cc-num cc-text-primary mt-1.5" dir="ltr">{{ products().length }}</p>
          <p class="text-xs cc-text-muted mt-1">{{ 'explorer.kpi.branchesSub' | t:{ count: session.activeTenant()?.branches?.length ?? 0 } }}</p>
        </div>
        <div class="cc-card p-4">
          <p class="text-xs cc-text-secondary font-medium">{{ 'explorer.kpi.lowStock' | t }}</p>
          <p
            class="text-2xl font-semibold tracking-tight cc-num mt-1.5"
            dir="ltr"
            [class]="lowStockCount() > 0 ? 'cc-text-danger' : 'cc-text-primary'">
            {{ lowStockCount() }}
          </p>
          <p class="text-xs cc-text-muted mt-1">{{ 'explorer.kpi.lowStockSub' | t }}</p>
        </div>
        <div class="cc-card p-4">
          <p class="text-xs cc-text-secondary font-medium">{{ 'explorer.kpi.agreements' | t }}</p>
          <p class="text-2xl font-semibold tracking-tight cc-num cc-text-primary mt-1.5" dir="ltr">{{ suppliersData()?.priceAgreements?.length ?? 0 }}</p>
          <p class="text-xs cc-text-muted mt-1">{{ 'explorer.kpi.agreementsSub' | t:{ count: suppliersData()?.suppliers?.length ?? 0 } }}</p>
        </div>
        <div class="cc-card p-4">
          <p class="text-xs cc-text-secondary font-medium">{{ 'explorer.kpi.orders' | t }}</p>
          <p class="text-2xl font-semibold tracking-tight cc-num cc-text-primary mt-1.5" dir="ltr">{{ orders().length }}</p>
          <p class="text-xs cc-text-muted mt-1">
            {{ 'explorer.kpi.ordersSub' | t }} <span class="cc-num font-medium" dir="ltr">{{ currency() }}</span>
          </p>
        </div>
      </div>

      @if (loading()) {
        <div class="cc-card p-10 text-center text-sm cc-text-secondary">
          {{ 'explorer.loading' | t }}
        </div>
      } @else {
        <!-- TAB 1: PRODUCTS & STOCKS -->
        @if (activeTab() === 'products') {
          <div class="cc-card overflow-hidden">
            <div class="p-4 border-b cc-divider flex flex-col sm:flex-row sm:items-center justify-between gap-3">
              <div class="relative flex-1 max-w-md">
                <input
                  type="text"
                  [(ngModel)]="searchTerm"
                  (ngModelChange)="loadProducts()"
                  [placeholder]="'explorer.searchPlaceholder' | t"
                  class="w-full cc-input px-3 py-1.5 text-sm" />
              </div>

              <label class="inline-flex items-center gap-2 text-xs font-medium cc-text-secondary cursor-pointer select-none">
                <input
                  type="checkbox"
                  [(ngModel)]="lowStockOnly"
                  (ngModelChange)="loadProducts()"
                  class="rounded cc-input focus:ring-0" />
                <span>{{ 'explorer.lowStockOnly' | t }} (<span class="cc-num" dir="ltr">{{ lowStockCount() }}</span>)</span>
              </label>
            </div>

            <div class="overflow-x-auto">
              <table class="w-full text-start border-collapse">
                <thead>
                  <tr class="cc-table-head text-[11px] font-medium uppercase tracking-wider">
                    <th class="py-3 px-4 text-start">{{ 'explorer.col.sku' | t }}</th>
                    <th class="py-3 px-4 text-start">{{ 'explorer.col.product' | t }}</th>
                    <th class="py-3 px-4 text-start">{{ 'explorer.col.category' | t }}</th>
                    <th class="py-3 px-4 text-end">{{ 'explorer.col.unitPrice' | t }}</th>
                    <th class="py-3 px-4 text-start">{{ 'explorer.col.branchStocks' | t }}</th>
                    <th class="py-3 px-4 text-end">{{ 'explorer.col.totalOnHand' | t }}</th>
                  </tr>
                </thead>
                <tbody class="cc-table-body text-sm">
                  @for (p of products(); track p.id) {
                    <tr class="cc-table-row">
                      <td class="py-3 px-4 whitespace-nowrap">
                        <span class="cc-num text-xs font-medium cc-text-primary" dir="ltr">{{ p.sku }}</span>
                        @if (p.hasLowStock) {
                          <span class="ms-2 px-1.5 py-0.5 text-[10px] font-medium rounded cc-badge-danger">
                            {{ 'explorer.badge.lowStock' | t }}
                          </span>
                        }
                      </td>
                      <td class="py-3 px-4">
                        <div class="font-medium cc-text-primary">{{ p.name }}</div>
                        <div class="text-xs cc-text-muted line-clamp-1 mt-0.5">{{ p.description }}</div>
                      </td>
                      <td class="py-3 px-4">
                        <span class="px-2 py-0.5 rounded cc-badge-neutral text-xs">{{ p.category }}</span>
                      </td>
                      <td class="py-3 px-4 text-end whitespace-nowrap">
                        <span class="cc-num text-xs cc-text-primary" dir="ltr">
                          {{ p.unitPrice | number:'1.2-2' }} <span class="cc-text-muted">{{ currency() }}</span>
                        </span>
                      </td>
                      <td class="py-3 px-4">
                        <div class="flex flex-wrap gap-1.5">
                          @for (bs of p.branchStocks; track bs.id) {
                            <span
                              class="inline-flex items-center gap-1.5 px-2 py-0.5 rounded text-xs"
                              [class]="bs.isLowStock ? 'cc-badge-danger' : 'cc-badge-neutral'">
                              <span>{{ bs.branchName }}:</span>
                              <span class="cc-num font-medium" dir="ltr">{{ bs.quantityOnHand }} / {{ bs.reorderLevel }}</span>
                            </span>
                          }
                        </div>
                      </td>
                      <td class="py-3 px-4 text-end">
                        <span
                          class="cc-num text-xs font-semibold"
                          dir="ltr"
                          [class]="p.hasLowStock ? 'cc-text-danger' : 'cc-text-success'">
                          {{ p.totalQuantityOnHand }}
                        </span>
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          </div>
        }

        <!-- TAB 2: SUPPLIERS & PRICE AGREEMENTS -->
        @if (activeTab() === 'suppliers' && suppliersData(); as supData) {
          <div class="space-y-6">
            <div class="grid grid-cols-1 md:grid-cols-3 gap-4">
              @for (s of supData.suppliers; track s.id) {
                <div class="cc-card p-4 space-y-2">
                  <div class="flex items-start justify-between gap-2">
                    <h3 class="text-sm font-semibold cc-text-primary">{{ s.name }}</h3>
                    <span class="text-[11px] px-2 py-0.5 rounded cc-badge-neutral whitespace-nowrap">
                      {{ 'explorer.netDays' | t:{ days: s.paymentTermsDays } }}
                    </span>
                  </div>
                  <p class="text-xs cc-text-secondary cc-num" dir="ltr">{{ s.email }}</p>
                  <p class="text-xs cc-text-success pt-1 font-medium">
                    {{ 'explorer.activeAgreementsCount' | t:{ count: s.activeAgreementsCount } }}
                  </p>
                </div>
              }
            </div>

            <div class="cc-card overflow-hidden">
              <div class="px-4 py-3 border-b cc-divider flex flex-wrap items-center justify-between gap-2">
                <h3 class="text-sm font-medium cc-text-primary">{{ 'explorer.agreementsTitle' | t }}</h3>
                <span class="text-xs cc-text-muted">{{ 'explorer.agreementsSubtitle' | t }}</span>
              </div>
              <div class="overflow-x-auto">
                <table class="w-full text-start border-collapse">
                  <thead>
                    <tr class="cc-table-head text-[11px] font-medium uppercase tracking-wider">
                      <th class="py-3 px-4 text-start">{{ 'explorer.col.supplier' | t }}</th>
                      <th class="py-3 px-4 text-start">{{ 'explorer.col.sku' | t }}</th>
                      <th class="py-3 px-4 text-start">{{ 'explorer.col.product' | t }}</th>
                      <th class="py-3 px-4 text-end">{{ 'explorer.col.agreedPrice' | t }}</th>
                      <th class="py-3 px-4 text-end">{{ 'explorer.col.catalogPrice' | t }}</th>
                      <th class="py-3 px-4 text-start">{{ 'explorer.col.validUntil' | t }}</th>
                    </tr>
                  </thead>
                  <tbody class="cc-table-body text-sm">
                    @for (a of supData.priceAgreements; track a.id) {
                      <tr class="cc-table-row">
                        <td class="py-3 px-4 cc-text-primary font-medium">{{ a.supplierName }}</td>
                        <td class="py-3 px-4"><span class="cc-num text-xs cc-text-secondary" dir="ltr">{{ a.sku }}</span></td>
                        <td class="py-3 px-4 cc-text-secondary">{{ a.productName }}</td>
                        <td class="py-3 px-4 text-end">
                          <span class="cc-num text-xs font-medium cc-text-success" dir="ltr">
                            {{ a.agreedUnitPrice | number:'1.2-2' }} <span class="cc-text-muted">{{ currency() }}</span>
                          </span>
                        </td>
                        <td class="py-3 px-4 text-end">
                          <span class="cc-num text-xs cc-text-secondary" dir="ltr">
                            {{ a.catalogUnitPrice | number:'1.2-2' }} <span class="cc-text-muted">{{ currency() }}</span>
                          </span>
                        </td>
                        <td class="py-3 px-4">
                          <span class="cc-num text-xs cc-text-secondary" dir="ltr">{{ a.validUntil | date:'mediumDate' }}</span>
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            </div>

            @if (supData.recentInvoices.length > 0) {
              <div class="cc-card overflow-hidden">
                <div class="px-4 py-3 border-b cc-divider">
                  <h3 class="text-sm font-medium cc-text-primary">{{ 'explorer.invoicesTitle' | t }}</h3>
                </div>
                <div class="overflow-x-auto">
                  <table class="w-full text-start border-collapse text-sm">
                    <thead>
                      <tr class="cc-table-head text-[11px] font-medium uppercase tracking-wider">
                        <th class="py-3 px-4 text-start">{{ 'explorer.col.invoiceNum' | t }}</th>
                        <th class="py-3 px-4 text-start">{{ 'explorer.col.supplier' | t }}</th>
                        <th class="py-3 px-4 text-start">{{ 'explorer.col.status' | t }}</th>
                        <th class="py-3 px-4 text-end">{{ 'explorer.col.totalDiscrepancy' | t }}</th>
                        <th class="py-3 px-4 text-start">{{ 'explorer.col.created' | t }}</th>
                      </tr>
                    </thead>
                    <tbody class="cc-table-body">
                      @for (inv of supData.recentInvoices; track inv.id) {
                        <tr class="cc-table-row">
                          <td class="py-3 px-4"><span class="cc-num text-xs cc-text-primary" dir="ltr">{{ inv.invoiceNumber }}</span></td>
                          <td class="py-3 px-4 cc-text-secondary">{{ inv.supplierName }}</td>
                          <td class="py-3 px-4">
                            <span
                              class="px-2 py-0.5 rounded text-[11px] font-medium"
                              [class]="inv.status === 'DiscrepancyFound' ? 'cc-badge-danger' : 'cc-badge-success'">
                              {{ ('status.' + inv.status) | t }}
                            </span>
                          </td>
                          <td class="py-3 px-4 text-end">
                            <span
                              class="cc-num text-xs font-medium"
                              dir="ltr"
                              [class]="inv.totalDiscrepancyAmount > 0 ? 'cc-text-danger' : 'cc-text-secondary'">
                              {{ inv.totalDiscrepancyAmount | number:'1.2-2' }} {{ currency() }}
                            </span>
                          </td>
                          <td class="py-3 px-4"><span class="cc-num text-xs cc-text-secondary" dir="ltr">{{ inv.createdAt | date:'short' }}</span></td>
                        </tr>
                      }
                    </tbody>
                  </table>
                </div>
              </div>
            }
          </div>
        }

        <!-- TAB 3: ORDERS -->
        @if (activeTab() === 'orders') {
          <div class="space-y-4">
            @for (order of orders(); track order.id) {
              <div class="cc-card overflow-hidden">
                <div class="p-4 flex flex-wrap items-center justify-between gap-3 border-b cc-divider">
                  <div>
                    <div class="flex items-center gap-2 flex-wrap">
                      <h3 class="text-sm font-semibold cc-text-primary">{{ order.customerName }}</h3>
                      <span class="px-2 py-0.5 rounded text-[11px] font-medium cc-badge-neutral" dir="ltr">
                        {{ order.channel }}
                      </span>
                      <span
                        class="px-2 py-0.5 rounded text-[11px] font-medium"
                        [class]="order.status === 'Delivered' || order.status === 'Confirmed'
                          ? 'cc-badge-success'
                          : order.status === 'Pending'
                            ? 'cc-badge-warning'
                            : 'cc-badge-neutral'">
                        {{ ('status.' + order.status) | t }}
                      </span>
                    </div>
                    <p class="text-xs cc-text-muted mt-1 cc-num" dir="ltr">
                      #{{ order.id.slice(0, 8) }} · {{ order.createdAt | date:'medium' }}
                    </p>
                  </div>
                  <div class="text-end">
                    <p class="text-[11px] uppercase tracking-wider cc-text-muted">{{ 'explorer.orderTotal' | t }}</p>
                    <p class="text-base font-semibold cc-num cc-text-primary mt-0.5" dir="ltr">
                      {{ order.totalAmount | number:'1.2-2' }} <span class="cc-text-muted text-xs">{{ currency() }}</span>
                    </p>
                  </div>
                </div>

                <div class="overflow-x-auto">
                  <table class="w-full text-start text-xs border-collapse">
                    <thead>
                      <tr class="cc-table-head text-[11px] font-medium uppercase tracking-wider">
                        <th class="py-2.5 px-4 text-start">{{ 'explorer.col.sku' | t }}</th>
                        <th class="py-2.5 px-4 text-start">{{ 'explorer.col.item' | t }}</th>
                        <th class="py-2.5 px-4 text-end">{{ 'explorer.col.qty' | t }}</th>
                        <th class="py-2.5 px-4 text-end">{{ 'explorer.col.unitPrice' | t }}</th>
                        <th class="py-2.5 px-4 text-end">{{ 'explorer.col.lineTotal' | t }}</th>
                      </tr>
                    </thead>
                    <tbody class="cc-table-body">
                      @for (item of order.items; track item.id) {
                        <tr class="cc-table-row">
                          <td class="py-2.5 px-4"><span class="cc-num cc-text-secondary" dir="ltr">{{ item.sku }}</span></td>
                          <td class="py-2.5 px-4 cc-text-primary">{{ item.productName }}</td>
                          <td class="py-2.5 px-4 text-end"><span class="cc-num cc-text-secondary" dir="ltr">{{ item.quantity }}</span></td>
                          <td class="py-2.5 px-4 text-end"><span class="cc-num cc-text-muted" dir="ltr">{{ item.unitPrice | number:'1.2-2' }}</span></td>
                          <td class="py-2.5 px-4 text-end"><span class="cc-num cc-text-primary font-medium" dir="ltr">{{ item.lineTotal | number:'1.2-2' }}</span></td>
                        </tr>
                      }
                    </tbody>
                  </table>
                </div>
              </div>
            }
          </div>
        }
      }
    </div>
  `
})
export class BusinessExplorerComponent {
  readonly session = inject(SessionService);
  private readonly api = inject(CommerceApiService);

  readonly activeTab = signal<ExplorerTab>('products');
  readonly loading = signal<boolean>(true);
  readonly products = signal<ProductStockSummaryDto[]>([]);
  readonly suppliersData = signal<SuppliersExplorerDto | null>(null);
  readonly orders = signal<OrderDto[]>([]);

  searchTerm = '';
  lowStockOnly = false;

  readonly currency = computed(() => this.session.activeTenant()?.currency ?? 'EGP');
  readonly lowStockCount = computed(() => this.products().filter((p) => p.hasLowStock).length);

  constructor() {
    effect(() => {
      const rev = this.session.contextRevision();
      if (rev > 0) {
        void this.loadAll();
      }
    });
  }

  async loadAll(): Promise<void> {
    this.loading.set(true);
    try {
      const [prods, sups, ords] = await Promise.all([
        firstValueFrom(this.api.getProducts(this.searchTerm, this.lowStockOnly)),
        firstValueFrom(this.api.getSuppliersExplorer()),
        firstValueFrom(this.api.getOrders())
      ]);
      this.products.set(prods);
      this.suppliersData.set(sups);
      this.orders.set(ords);
    } finally {
      this.loading.set(false);
    }
  }

  async loadProducts(): Promise<void> {
    const prods = await firstValueFrom(this.api.getProducts(this.searchTerm, this.lowStockOnly));
    this.products.set(prods);
  }
}

export interface BranchDto {
  id: string;
  tenantId: string;
  name: string;
  location: string;
}

export interface TenantDto {
  id: string;
  name: string;
  businessMode: 'B2B_ERP' | 'ECommerce' | string;
  currency: string;
  defaultReturnPolicyDays: number;
  branches: BranchDto[];
}

export interface DevTokenResponseDto {
  accessToken: string;
  role: 'Admin' | 'BranchManager' | 'Cashier' | string;
  fullName: string;
  email: string;
  tenantId: string;
  expiresAtUtc: string;
}

export interface BranchStockItemDto {
  id: string;
  branchId: string;
  branchName: string;
  branchLocation: string;
  productId: string;
  sku: string;
  productName: string;
  quantityOnHand: number;
  reorderLevel: number;
  isLowStock: boolean;
}

export interface ProductStockSummaryDto {
  id: string;
  tenantId: string;
  sku: string;
  name: string;
  category: string;
  unitPrice: number;
  description: string;
  totalQuantityOnHand: number;
  hasLowStock: boolean;
  branchStocks: BranchStockItemDto[];
}

export interface SupplierDto {
  id: string;
  tenantId: string;
  name: string;
  email: string;
  paymentTermsDays: number;
  activeAgreementsCount: number;
}

export interface SupplierPriceAgreementDto {
  id: string;
  supplierId: string;
  supplierName: string;
  productId: string;
  sku: string;
  productName: string;
  catalogUnitPrice: number;
  agreedUnitPrice: number;
  ValidUntil?: string;
  validUntil: string;
  isExpired: boolean;
}

export interface SupplierInvoiceSummaryDto {
  id: string;
  supplierId: string;
  supplierName: string;
  invoiceNumber: string;
  status: string;
  totalDiscrepancyAmount: number;
  lineCount: number;
  createdAt: string;
}

export interface SuppliersExplorerDto {
  suppliers: SupplierDto[];
  priceAgreements: SupplierPriceAgreementDto[];
  recentInvoices: SupplierInvoiceSummaryDto[];
}

export interface OrderItemDto {
  id: string;
  productId: string | null;
  sku: string;
  productName: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
}

export interface OrderDto {
  id: string;
  tenantId: string;
  customerName: string;
  channel: string;
  status: string;
  totalAmount: number;
  createdAt: string;
  items: OrderItemDto[];
}

export interface InvoiceDiscrepancyLineDto {
  sku: string;
  description: string;
  productId: string | null;
  quantity: number;
  billedUnitPrice: number;
  agreedUnitPrice: number | null;
  unitVariance: number;
  lineDiscrepancyAmount: number;
  hasDiscrepancy: boolean;
  matchStatus: string;
}

export interface InvoiceIntakeAnalysisResultDto {
  savedInvoiceId: string;
  isStubAiExtraction: boolean;
  phaseBannerMessage: string;
  supplierId: string;
  supplierName: string;
  invoiceNumber: string;
  currency: string;
  status: string;
  totalBilledAmount: number;
  totalAgreedAmount: number;
  totalDiscrepancyAmount: number;
  lines: InvoiceDiscrepancyLineDto[];
}

export interface EnrichedOrderDraftLineDto {
  sku: string;
  requestedItemText: string;
  matchedProductId: string | null;
  matchedProductName: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
  availableStock: number;
  isInStock: boolean;
}

export interface EnrichedOrderDraftResultDto {
  isStubAiParsing: boolean;
  phaseBannerMessage: string;
  customerName: string;
  detectedLanguage: string;
  channel: string;
  estimatedTotalAmount: number;
  currency: string;
  lines: EnrichedOrderDraftLineDto[];
}

export interface KnowledgeDocumentDto {
  id: string;
  tenantId: string;
  branchId: string | null;
  branchName: string | null;
  title: string;
  fileName: string;
  documentType: 'Policy' | 'Contract' | 'Catalog' | string;
  isIndexed: boolean;
  uploadedAt: string;
}

export interface KnowledgeCitationDto {
  documentId: string;
  documentTitle: string;
  fileName: string;
  documentType: string;
  snippet: string;
  relevanceScore: number;
}

export interface KnowledgeSearchResponseDto {
  isStubResult: boolean;
  phaseNotice: string;
  synthesizedAnswer: string;
  citations: KnowledgeCitationDto[];
}

export interface PendingAgentActionDto {
  id: string;
  tenantId: string;
  requestedByUserId: string;
  actionType: string;
  payloadJson: string;
  reasoningSummary: string;
  status: 'Pending' | 'Approved' | 'Rejected' | string;
  createdAt: string;
  reviewedAt: string | null;
  reviewedByUserId: string | null;
  reviewNotes: string | null;
  executionSummary?: string | null;
}

export interface AgentExecutionResultDto {
  isStubResult: boolean;
  phaseNotice: string;
  agentResponse: string;
  createdPendingActionId: string | null;
  invokedToolsPlaceholder: string[];
}

export interface AiAuditLogDto {
  id: string;
  tenantId: string;
  userId: string;
  featureName: string;
  modelName: string;
  inputTokens: number;
  outputTokens: number;
  totalTokens: number;
  estimatedCostUsd: number;
  latencyMs: number;
  isCacheHit: boolean;
  createdAt: string;
}

export interface AiOpsDashboardDto {
  totalRequests: number;
  totalInputTokens: number;
  totalOutputTokens: number;
  totalTokens: number;
  estimatedTotalCostUsd: number;
  cacheHitRatePercent: number;
  averageLatencyMs: number;
  todaySpendUsd: number;
  dailyBudgetLimitUsd: number;
  budgetUsedPercent: number;
  auditLogs: AiAuditLogDto[];
}

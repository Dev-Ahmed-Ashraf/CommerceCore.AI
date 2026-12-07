using CommerceCore.Domain.Enums;

namespace CommerceCore.Application.DTOs;

// Auth & Multi-Tenancy DTOs
public record TenantDto(
    Guid Id,
    string Name,
    string BusinessMode,
    string Currency,
    int DefaultReturnPolicyDays,
    IReadOnlyList<BranchDto> Branches);

public record BranchDto(
    Guid Id,
    Guid TenantId,
    string Name,
    string Location);

public record DemoUserDto(
    Guid Id,
    string FullName,
    string Email,
    string Role,
    Guid? DefaultTenantId);

public record DevTokenRequestDto(
    string Role,
    Guid TenantId);

public record DevTokenResponseDto(
    string AccessToken,
    string Role,
    string FullName,
    string Email,
    Guid TenantId,
    DateTime ExpiresAtUtc);

// Business Explorer DTOs
public record ProductStockSummaryDto(
    Guid Id,
    Guid TenantId,
    string Sku,
    string Name,
    string Category,
    decimal UnitPrice,
    string Description,
    int TotalQuantityOnHand,
    bool HasLowStock,
    IReadOnlyList<BranchStockItemDto> BranchStocks);

public record BranchStockItemDto(
    Guid Id,
    Guid BranchId,
    string BranchName,
    string BranchLocation,
    Guid ProductId,
    string Sku,
    string ProductName,
    int QuantityOnHand,
    int ReorderLevel,
    bool IsLowStock);

public record SupplierDto(
    Guid Id,
    Guid TenantId,
    string Name,
    string Email,
    int PaymentTermsDays,
    int ActiveAgreementsCount);

public record SupplierPriceAgreementDto(
    Guid Id,
    Guid SupplierId,
    string SupplierName,
    Guid ProductId,
    string Sku,
    string ProductName,
    decimal CatalogUnitPrice,
    decimal AgreedUnitPrice,
    DateTime ValidUntil,
    bool IsExpired);

public record SuppliersExplorerDto(
    IReadOnlyList<SupplierDto> Suppliers,
    IReadOnlyList<SupplierPriceAgreementDto> PriceAgreements,
    IReadOnlyList<SupplierInvoiceSummaryDto> RecentInvoices);

public record SupplierInvoiceSummaryDto(
    Guid Id,
    Guid SupplierId,
    string SupplierName,
    string InvoiceNumber,
    string Status,
    decimal TotalDiscrepancyAmount,
    int LineCount,
    DateTime CreatedAt);

public record OrderDto(
    Guid Id,
    Guid TenantId,
    string CustomerName,
    string Channel,
    string Status,
    decimal TotalAmount,
    DateTime CreatedAt,
    IReadOnlyList<OrderItemDto> Items);

public record OrderItemDto(
    Guid Id,
    Guid? ProductId,
    string Sku,
    string ProductName,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal);

// Phase 1: Smart Intake DTOs
public record ExtractedSupplierInvoiceDto(
    bool IsStubResult,
    string PhaseNotice,
    string DetectedSupplierName,
    string InvoiceNumber,
    DateTime? InvoiceDate,
    string Currency,
    IReadOnlyList<ExtractedInvoiceLineDto> Items);

public record ExtractedInvoiceLineDto(
    string Sku,
    string Description,
    int Quantity,
    decimal BilledUnitPrice);

public record InvoiceDiscrepancyLineDto(
    string Sku,
    string Description,
    Guid? ProductId,
    int Quantity,
    decimal BilledUnitPrice,
    decimal? AgreedUnitPrice,
    decimal UnitVariance,
    decimal LineDiscrepancyAmount,
    bool HasDiscrepancy,
    string MatchStatus);

public record InvoiceIntakeAnalysisResultDto(
    Guid SavedInvoiceId,
    bool IsStubAiExtraction,
    string PhaseBannerMessage,
    Guid SupplierId,
    string SupplierName,
    string InvoiceNumber,
    string Currency,
    string Status,
    decimal TotalBilledAmount,
    decimal TotalAgreedAmount,
    decimal TotalDiscrepancyAmount,
    IReadOnlyList<InvoiceDiscrepancyLineDto> Lines);

public record ParsedOrderDraftDto(
    bool IsStubResult,
    string PhaseNotice,
    string CustomerName,
    string DetectedLanguage,
    OrderChannel Channel,
    IReadOnlyList<ParsedOrderLineDraftDto> Items);

public record ParsedOrderLineDraftDto(
    string Sku,
    string RequestedItemText,
    int Quantity);

public record EnrichedOrderDraftResultDto(
    bool IsStubAiParsing,
    string PhaseBannerMessage,
    string CustomerName,
    string DetectedLanguage,
    string Channel,
    decimal EstimatedTotalAmount,
    string Currency,
    IReadOnlyList<EnrichedOrderDraftLineDto> Lines);

public record EnrichedOrderDraftLineDto(
    string Sku,
    string RequestedItemText,
    Guid? MatchedProductId,
    string MatchedProductName,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    int AvailableStock,
    bool IsInStock,
    string MatchStatus = "Exact SKU Match");

public record ProductSemanticMatch(
    Guid ProductId,
    string Sku,
    float Score);

public record TenantCatalogSyncResultDto(
    Guid TenantId,
    string TenantName,
    int ProductsIndexed);

public record ProductCatalogSyncResponseDto(
    string CollectionName,
    int TotalProductsIndexed,
    IReadOnlyList<TenantCatalogSyncResultDto> Tenants);

// Phase 2: Knowledge & Copilot DTOs
public record KnowledgeDocumentDto(
    Guid Id,
    Guid TenantId,
    Guid? BranchId,
    string? BranchName,
    string Title,
    string FileName,
    string DocumentType,
    bool IsIndexed,
    DateTime UploadedAt);

public record DocumentIndexingResultDto(
    Guid DocumentId,
    bool IsStubResult,
    bool IsIndexed,
    int ChunksCreated,
    string Message);

public record KnowledgeDocumentIngestionRequest(
    Guid TenantId,
    Guid? BranchId,
    Guid DocumentId,
    string Title,
    string FileName,
    string DocumentType,
    Stream? FileStream = null,
    string? RawText = null);

public record KnowledgeCitationDto(
    Guid DocumentId,
    string DocumentTitle,
    string FileName,
    string DocumentType,
    string Snippet,
    double RelevanceScore);

public record KnowledgeSearchResponseDto(
    bool IsStubResult,
    string PhaseNotice,
    string SynthesizedAnswer,
    IReadOnlyList<KnowledgeCitationDto> Citations);

public record KnowledgeRetrievalContextDto(
    bool HasMatches,
    string SystemPrompt,
    string UserPromptWithContext,
    string ShortCircuitAnswer,
    string PhaseNotice,
    IReadOnlyList<KnowledgeCitationDto> Citations);

// Phase 3: Operations Agent & HITL DTOs
public record AgentExecutionResultDto(
    bool IsStubResult,
    string PhaseNotice,
    string AgentResponse,
    Guid? CreatedPendingActionId,
    IReadOnlyList<string> InvokedToolsPlaceholder);

public record PendingAgentActionDto(
    Guid Id,
    Guid TenantId,
    string RequestedByUserId,
    string ActionType,
    string PayloadJson,
    string ReasoningSummary,
    string Status,
    DateTime CreatedAt,
    DateTime? ReviewedAt,
    string? ReviewedByUserId,
    string? ReviewNotes,
    string? ExecutionSummary = null);

// Phase 4: Guardrails & AI Ops ROI DTOs
public record GuardrailValidationResultDto(
    bool IsAllowed,
    bool IsStubResult,
    string? BlockedReason,
    string PhaseNotice);

public record AiAuditLogDto(
    Guid Id,
    Guid TenantId,
    string UserId,
    string FeatureName,
    string ModelName,
    int InputTokens,
    int OutputTokens,
    int TotalTokens,
    decimal EstimatedCostUsd,
    int LatencyMs,
    bool IsCacheHit,
    DateTime CreatedAt);

public record AiOpsDashboardDto(
    int TotalRequests,
    long TotalInputTokens,
    long TotalOutputTokens,
    long TotalTokens,
    decimal EstimatedTotalCostUsd,
    double CacheHitRatePercent,
    double AverageLatencyMs,
    decimal TodaySpendUsd,
    decimal DailyBudgetLimitUsd,
    double BudgetUsedPercent,
    IReadOnlyList<AiAuditLogDto> AuditLogs);

// Phase 2 Diagnostics: Qdrant + Embeddings Verification DTO
public record EmbeddingPingResultDto(
    bool QdrantConnected,
    string QdrantStatus,
    string CollectionName,
    string EmbeddingModel,
    int VectorLength,
    double SimilarPairScore,
    double UnrelatedPairScore,
    IReadOnlyList<string> TestInputs);

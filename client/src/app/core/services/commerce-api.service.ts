import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  AgentExecutionResultDto,
  AiOpsDashboardDto,
  EnrichedOrderDraftResultDto,
  InvoiceIntakeAnalysisResultDto,
  KnowledgeDocumentDto,
  KnowledgeSearchResponseDto,
  OrderDto,
  PendingAgentActionDto,
  ProductStockSummaryDto,
  SuppliersExplorerDto
} from '../models/api.models';

@Injectable({ providedIn: 'root' })
export class CommerceApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiBaseUrl;

  // 1. Business Data Explorer
  getProducts(search?: string, lowStockOnly = false): Observable<ProductStockSummaryDto[]> {
    let params = new HttpParams().set('lowStockOnly', lowStockOnly);
    if (search?.trim()) {
      params = params.set('search', search.trim());
    }
    return this.http.get<ProductStockSummaryDto[]>(`${this.baseUrl}/api/explorer/products`, { params });
  }

  getSuppliersExplorer(): Observable<SuppliersExplorerDto> {
    return this.http.get<SuppliersExplorerDto>(`${this.baseUrl}/api/explorer/suppliers`);
  }

  getOrders(): Observable<OrderDto[]> {
    return this.http.get<OrderDto[]>(`${this.baseUrl}/api/explorer/orders`);
  }

  // 2. Smart Intake (Phase 1)
  analyzeInvoice(file: File | null, supplierId?: string): Observable<InvoiceIntakeAnalysisResultDto> {
    const formData = new FormData();
    if (file) {
      formData.append('file', file, file.name);
    }
    if (supplierId) {
      formData.append('supplierId', supplierId);
    }
    return this.http.post<InvoiceIntakeAnalysisResultDto>(`${this.baseUrl}/api/intake/invoice`, formData);
  }

  parseWhatsAppOrder(rawMessage: string): Observable<EnrichedOrderDraftResultDto> {
    return this.http.post<EnrichedOrderDraftResultDto>(`${this.baseUrl}/api/intake/whatsapp-order`, {
      rawMessage
    });
  }

  // 3. Knowledge & Copilot (Phase 2)
  getKnowledgeDocuments(): Observable<KnowledgeDocumentDto[]> {
    return this.http.get<KnowledgeDocumentDto[]>(`${this.baseUrl}/api/knowledge/documents`);
  }

  uploadKnowledgeDocument(
    title: string,
    documentType: string,
    branchId: string | null,
    file: File | null
  ): Observable<KnowledgeDocumentDto> {
    const formData = new FormData();
    formData.append('title', title);
    formData.append('documentType', documentType);
    if (branchId) {
      formData.append('branchId', branchId);
    }
    if (file) {
      formData.append('file', file, file.name);
    }
    return this.http.post<KnowledgeDocumentDto>(`${this.baseUrl}/api/knowledge/documents`, formData);
  }

  askCopilot(query: string, branchId: string | null = null): Observable<KnowledgeSearchResponseDto> {
    return this.http.post<KnowledgeSearchResponseDto>(`${this.baseUrl}/api/knowledge/ask`, {
      query,
      branchId
    });
  }

  // 4. Approval Queue & Operations Agent (Phase 3)
  getPendingActions(status?: string): Observable<PendingAgentActionDto[]> {
    let params = new HttpParams();
    if (status && status !== 'All') {
      params = params.set('status', status);
    }
    return this.http.get<PendingAgentActionDto[]>(`${this.baseUrl}/api/approvals`, { params });
  }

  reviewAction(id: string, approve: boolean, reviewNotes?: string): Observable<PendingAgentActionDto> {
    return this.http.post<PendingAgentActionDto>(`${this.baseUrl}/api/approvals/${id}/review`, {
      approve,
      reviewNotes
    });
  }

  executeAgentPrompt(prompt: string): Observable<AgentExecutionResultDto> {
    return this.http.post<AgentExecutionResultDto>(`${this.baseUrl}/api/approvals/agent-prompt`, {
      prompt
    });
  }

  // 5. AI Ops & ROI Dashboard (Phase 4)
  getAiOpsDashboard(): Observable<AiOpsDashboardDto> {
    return this.http.get<AiOpsDashboardDto>(`${this.baseUrl}/api/ai-ops/dashboard`);
  }
}

# CommerceCore.AI

**Pluggable Multi-Tenant AI Sidecar Engine for B2B ERP, Distribution, and E-Commerce Operations.**

![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![Angular 21](https://img.shields.io/badge/Angular-21-DD0031?style=flat-square&logo=angular&logoColor=white)
![Microsoft.Extensions.AI](https://img.shields.io/badge/Microsoft.Extensions.AI-11.0.1-0078D4?style=flat-square)
![MCP](https://img.shields.io/badge/MCP-Streamable%20HTTP%202.4.1-1F2937?style=flat-square)
![Qdrant](https://img.shields.io/badge/Qdrant-Vector%20DB-DC244C?style=flat-square)
![SQL Server 2022](https://img.shields.io/badge/SQL%20Server-2022-CC2927?style=flat-square&logo=microsoftsqlserver&logoColor=white)

**CommerceCore.AI** eliminates revenue leakage and manual operational bottlenecks for multi-branch B2B distributors and e-commerce teams by attaching a tenant-isolated AI layer directly onto existing ERP data. It pairs multimodal supplier invoice auditing, multilingual WhatsApp order intake, and grounded policy RAG with an autonomous operations agent and a JWT-protected **Model Context Protocol (MCP)** server. Every financial calculation runs deterministically in C# `decimal` arithmetic, and every state-mutating AI action is gated behind a **Human-in-the-Loop (HITL)** Manager Approval Queue.

---

## Demo Preview

### End-to-End Video Walkthrough
> **Inline Video Embed (GitHub):** `docs/assets/demo-video.mp4` (`20.57 MB`) is kept local and gitignored to keep repository history lightweight. After pushing, open `README.md` in GitHub's web editor and drag-and-drop `docs/assets/demo-video.mp4` onto the line below so GitHub hosts it and renders an inline MP4 player.

<!-- Drop docs/assets/demo-video.mp4 here on GitHub -->

### Sample Test Invoice
Want to test the invoice discrepancy & duplicate-idempotency pipeline yourself? Download the sample supplier invoice PDF: **[`Example_Of_Supplier_Invoice_INV-NILE-2026-9104.pdf`](docs/assets/Example_Of_Supplier_Invoice_INV-NILE-2026-9104.pdf)** (`156.9 KB`).

| View | Preview | What It Demonstrates |
| :--- | :---: | :--- |
| **System Architecture** | ![Architecture](docs/assets/01-architecture.png) | Multi-tenant sidecar architecture, `IChatClient` middleware pipeline, MCP edge, and isolated SQL/Qdrant stores. |
| **Claude Desktop MCP Briefing (Part 1)** | ![Claude MCP Briefing Part 1](docs/assets/02-claude-mcp-briefing-1.png) | Live `daily_executive_briefing` prompt chaining inventory, supplier agreement, and invoice discrepancy tools over `/mcp` (Executive Summary & Cash Leaks). |
| **Claude Desktop MCP Briefing (Part 2)** | ![Claude MCP Briefing Part 2](docs/assets/02-claude-mcp-briefing-2.png) | Stockout risk & smart reorder plan cross-checked against active supplier overcharges plus a ready-to-send dispute action draft. |
| **HITL Approval Queue** | ![HITL Approval Queue](docs/assets/03-hitl-approval-queue.png) | `PendingAgentActions` workflow where AI proposals wait for `Admin`/`BranchManager` review and execution receipts. |
| **Invoice Discrepancy Audit** | ![Invoice Discrepancy](docs/assets/04-invoice-discrepancy.png) | Vision/PDF extraction reconciled deterministically against active `SupplierPriceAgreements` with `409 Conflict` duplicate blocking. |
| **MCP Security Inspector** | ![MCP Security Inspector](docs/assets/05-mcp-security-inspector.png) | JWT authentication enforcement, RBAC-blocked write proposals, and constructor-bound tenant isolation via MCP Inspector. |

---

## Core Capabilities

### 1. Multi-Tenant Operations & Financial AI Copilot
- Exposed via `POST /api/approvals/agent-prompt` and powered by [`LiveOperationsAgentService`](src/CommerceCore.Infrastructure.AI/Agents/LiveOperationsAgentService.cs) using `Microsoft.Extensions.AI` automatic function calling (`AllowConcurrentInvocation = false` to protect scoped EF Core `DbContext` instances).
- Executes cross-tool reasoning across live inventory, branch reorder levels, contracted supplier price agreements, and recent invoice discrepancies in both **English** and **Arabic**.
- Includes [`GeminiThoughtSignatureHandler`](src/CommerceCore.Infrastructure.AI/Middleware/GeminiThoughtSignatureHandler.cs) to preserve Gemini 3.x `extra_content.google.thought_signature` metadata across multi-turn tool-calling loops without buffering SSE streaming responses.

### 2. Automated Supplier Invoice Auditing & Discrepancy Detection
- Exposed via `POST /api/intake/invoice` (`multipart/form-data`, up to 15 MB; supports `.png`, `.jpg`, `.jpeg`, `.webp`, and `.pdf`).
- [`AiDocumentIntakeService`](src/CommerceCore.Infrastructure.AI/Extraction/AiDocumentIntakeService.cs) extracts structured header and line-item data at `Temperature = 0.0`—sending raster images directly as multimodal `DataContent`, and parsing digital PDFs via `PdfPig` (with automatic embedded-image fallback for scanned PDFs).
- [`InvoiceDiscrepancyCalculator`](src/CommerceCore.Application/Services/InvoiceDiscrepancyCalculator.cs) reconciles every billed SKU against active SQL Server `SupplierPriceAgreements` using deterministic C# `decimal` math.
- Enforces **two-layer idempotency**: normalizes `InvoiceNumber` (`Trim().ToUpperInvariant()`), checks `(TenantId, SupplierId, InvoiceNumber)` to return HTTP **`409 Conflict`** with `existingInvoiceId`, and backs it with a SQL Server **filtered unique index** (`IX_SupplierInvoices_TenantId_SupplierId_InvoiceNumber`).

### 3. Human-in-the-Loop (HITL) Approval Queue
- AI write-proposal tools **never** execute state-changing ERP actions directly—they only insert `Pending` rows into `PendingAgentActions`.
- Managers review proposals in the Angular **Approval Queue** console backed by:
  - `GET /api/approvals` (filterable by `status`)
  - `POST /api/approvals/{id}/review` (strict `Admin`/`BranchManager` RBAC, tenant ownership check, and idempotent state transition returning `409 Conflict` if already reviewed).
- [`ApprovalActionExecutor`](src/CommerceCore.Infrastructure.AI/Agents/ApprovalActionExecutor.cs) handles approved proposals:
  - **`CreatePurchaseOrder`:** generates a `PO-YYYYMMDD-XXXX` reference and logs execution in `AiAuditLogs` *(ERP PO table persistence is not yet wired)*.
  - **`SendDiscrepancyEmail`:** moves the matched `SupplierInvoice` to `InvoiceStatus.DiscrepancyHold` in SQL, dispatches via [`SimulatedSupplierNotificationService`](src/CommerceCore.Infrastructure.AI/Agents/SimulatedSupplierNotificationService.cs) *(logged/simulated receipt; SMTP provider not yet wired)*, and writes an `AiAuditLog` entry.

### 4. Production Streamable HTTP MCP Server (`/mcp`)
Built with `ModelContextProtocol.AspNetCore` (`2.4.1`) and protected by unconditional JWT Bearer authentication (`app.MapMcp("/mcp").RequireAuthorization()`), exposing the exact same domain tools to external AI hosts (Claude Desktop, MCP Inspector).

#### MCP Tools — Read-Only (`ErpMcpTools.cs`)
| Tool Name | Purpose |
| :--- | :--- |
| `get_low_stock_products` | Finds products with total stock `<= threshold` (default `20`) or any branch below its reorder level, with per-branch breakdown. |
| `get_product_stock_details` | Searches live inventory by exact/partial SKU, product name, or category keyword. |
| `get_supplier_price_agreements` | Queries active B2B supplier price agreements filtered by SKU, product name, or supplier name (`""` returns all). |
| `get_recent_invoice_discrepancies` | Retrieves recent supplier invoices and flagged price discrepancies/overcharges (up to 20). |

#### MCP Tools — HITL Write Proposals (`ErpMcpWriteTools.cs`)
| Tool Name | MCP Annotations | RBAC | Purpose |
| :--- | :--- | :--- | :--- |
| `propose_purchase_order` | `ReadOnly = false`, `Destructive = false`, `Idempotent = false` | `Admin`, `BranchManager` (`Manager`) | Queues a `Pending` Purchase Order proposal using the active SQL contract price (never executes/sends the PO directly). |
| `propose_discrepancy_email` | `ReadOnly = false`, `Destructive = false`, `Idempotent = false` | `Admin`, `BranchManager` (`Manager`) | Computes exact overcharge in C# and queues a `Pending` supplier dispute email proposal (never sends directly). |

#### MCP Resource & Prompt
| Type | Name / URI | Description |
| :--- | :--- | :--- |
| **Resource** | `commercecore://tenant/profile` (`ErpMcpResources.cs`) | Read-only JSON metadata for the authenticated tenant (name, currency, and branches). |
| **Prompt** | `daily_executive_briefing` (`ErpMcpPrompts.cs`) | 60-second Morning Operations & Financial Briefing (`stockThreshold`, `invoiceLimit`, `language`) that cross-checks invoice overcharges against low-stock SKUs and contracted suppliers. |

### 5. Additional Verified Platform Modules
- **Multi-Tenant RAG Pipeline & SignalR Streaming Copilot:** Uploads `.pdf`, `.txt`, and `.md` documents (`POST /api/knowledge/documents`, `Admin`/`BranchManager` only) via `PdfPig` + `TextChunker` (`800` chars / `150` overlap) and 768-dim `gemini-embedding-001` vectors into Qdrant `commercecore_knowledge` with keyword payload indexes (`tenant_id`, `branch_id`, `document_id`). Streams grounded answers token-by-token over SignalR **`/hubs/copilot`** (`StreamCopilotQuery`) or REST `POST /api/knowledge/ask` with branch + `"ALL"` pre-filtering, a `0.55` similarity hallucination short-circuit (skips LLM on 0 hits), and verified citations.
- **WhatsApp Order Parsing & Hybrid SKU Resolution:** `POST /api/intake/whatsapp-order` parses unstructured Arabic, English, or Franco-Arab messages at `Temperature = 0.0`, resolves SKUs via **exact SQL match first**, falls back to **Qdrant semantic search** (`commercecore_products`, score `>= 0.60`), and enriches live SQL pricing & stock. Product vectors are synced via `POST /api/ai/sync-product-catalog` (diagnostics check at `GET /api/ai/embedding-ping`).
- **FinOps Telemetry, Multi-Tenant Caching & Guardrails:**
  - `CachingChatClient` — SHA-256 key combining `tenantId`, `cacheVersion` (O(1) invalidation via `TenantAiCacheInvalidator` on document ingestion/deletion), `modelId`, `featureName`, and normalized message text; 15-minute sliding TTL; supports both non-streaming and streaming; explicitly bypasses tool calls, Vision `DataContent`, missing `TenantId`, and `BypassCache = true`.
  - `TenantBudgetGuardChatClient` — sits **inside** `CachingChatClient` so free cache hits succeed even after exhausting a tenant's daily UTC USD budget (`AiGuardrails:DefaultDailyBudgetUsd`), while billable cache misses throw `AiBudgetExceededException` (`429 Too Many Requests`).
  - `AuditLoggingChatClient` — wraps `CachingChatClient` to persist every miss and hit (`IsCacheHit = true`, `0` tokens, `$0.00` cost, real latency) into `AiAuditLogs`.
  - `GeminiTransientRetryHandler` — retries transient `429`/`502`/`503`/`504`/`HttpRequestException` with exponential backoff (`1s`, `2s`) and a `45s` timeout; never retries `400`/`401`/`403`/`404`.
  - `GET /api/ai-ops/dashboard` — exposes request/token/cost KPIs, cache hit rate, today's UTC spend, daily budget limit, budget utilization %, and the SQL audit ledger.
- **Bilingual Enterprise Angular 21 Console:** Standalone components with Signals, Tailwind CSS v4, Light/Dark themes, and full English/Arabic RTL switching across 5 views (`Business Explorer`, `Smart Intake`, `Knowledge & Copilot`, `Approval Queue`, and `AI Ops & ROI`).

---

## System Architecture

```mermaid
flowchart TB
    subgraph Clients["Client Layer"]
        Angular["Angular 21 Console (EN/AR RTL, Signals)"]
        McpClients["External AI Hosts (Claude Desktop / MCP Inspector)"]
    end

    subgraph Api["CommerceCore.API (.NET 8)"]
        Rest["REST Controllers (/api/explorer, /intake, /knowledge, /approvals, /ai-ops)"]
        Hub["SignalR Hub (/hubs/copilot)"]
        Mcp["Streamable HTTP MCP (/mcp, JWT Required)"]
        Auth["JWT Auth, HttpTenantContext & GlobalExceptionHandler"]
    end

    subgraph Core["CommerceCore.Application & Domain"]
        Cqrs["MediatR CQRS + FluentValidation + Discrepancy Math"]
        Contracts["Repository, AI & Cache-Invalidation Interfaces"]
    end

    subgraph Ai["CommerceCore.Infrastructure.AI"]
        Pipeline["IChatClient Pipeline (FunctionInvoking -> Logging -> Audit -> Caching -> BudgetGuard -> OpenAIChatClient)"]
        HttpRes["HTTP Handlers (ThoughtSignature -> TransientRetry)"]
        Rag["Qdrant RAG & Product Vector Services"]
        Tools["ErpReadTools & ErpWriteProposalTools (Constructor-Bound tenantId)"]
    end

    subgraph External["Providers & Persistence"]
        Gemini["Gemini OpenAI-Compatible API (gemini-3.5-flash-lite & gemini-embedding-001)"]
        Sql["SQL Server 2022 / LocalDB (EF Core 8)"]
        Qdrant["Qdrant Vector DB (gRPC :6334)"]
    end

    Angular --> Rest
    Angular --> Hub
    McpClients --> Mcp
    Rest --> Auth
    Hub --> Auth
    Mcp --> Auth
    Auth --> Cqrs
    Mcp --> Tools
    Cqrs --> Contracts
    Cqrs --> Pipeline
    Cqrs --> Rag
    Tools --> Sql
    Pipeline --> HttpRes --> Gemini
    Rag --> Gemini
    Rag --> Qdrant
    Cqrs --> Sql
```

---

## Security & AI Engineering Highlights

- **Constructor-Bound Multi-Tenant Isolation:** `tenantId` is injected into `ErpReadTools` and `ErpWriteProposalTools` via their C# constructors—it is **never** exposed as an LLM tool parameter, preventing prompt-injection cross-tenant exfiltration.
- **Strict JWT Tenant Enforcement:**
  - **REST (`HttpTenantContext`):** Authenticated requests resolve `tenant_id` exclusively from the signed JWT claim (`X-Tenant-Id` cannot override it). Missing role claims default to least-privilege `Cashier`.
  - **SignalR (`CopilotHub`):** `StreamCopilotQuery` no longer accepts a client-supplied `tenantId`; it reads `tenant_id` from `Context.User`.
  - **MCP (`/mcp` & `McpTenantResolver`):** Unconditionally protected by `.RequireAuthorization()`, reading `tenant_id` and role exclusively from verified JWT claims outside dev overrides.
- **Defense-in-Depth RBAC:** Write-proposal tools (`propose_purchase_order`, `propose_discrepancy_email`) are **not attached** for `Cashier` in `LiveOperationsAgentService`, blocked in `ErpMcpWriteTools` (`Admin`/`BranchManager` required), and enforced again in `ReviewPendingAgentActionCommandHandler` (`403 Forbidden`).
- **Deterministic Financial Arithmetic:** Unit variances, contract totals, and overcharge disputes are computed strictly in C# `decimal` against SQL Server `SupplierPriceAgreements`—never delegated to LLM math.
- **Duplicate Invoice Idempotency:** Normalized `(TenantId, SupplierId, InvoiceNumber)` uniqueness is enforced at both the MediatR handler (`409 Conflict` + `existingInvoiceId`) and SQL Server (filtered unique index excluding null, empty, and `"UNKNOWN"` invoice numbers).
- **Development-Only Safeguards:** `POST /api/auth/dev-token`, `GET /api/auth/demo-users`, and `GET /api/ai/ping` are strictly gated to `Development`; `GET /api/tenants` requires authentication outside `Development`.
- **Transparent Current Boundaries:** `StubAiGuardrailService` is currently registered as a pass-through placeholder for prompt-injection/PII classifiers, `SimulatedSupplierNotificationService` simulates email dispatch locally, and `tests/CommerceCore.AI.Evaluations` contains the foundational discrepancy unit test awaiting full golden-dataset evaluation suites.

---

## Repository Structure & Exact Tech Stack

```text
CommerceCore.AI/
├── docs/assets/                          # Demo screenshots referenced by README
├── src/
│   ├── CommerceCore.Domain/              # 14 Entities, Enums, AppRoles, Value Objects (zero dependencies)
│   ├── CommerceCore.Application/         # MediatR CQRS, FluentValidation, DTOs, Discrepancy Math, Custom Exceptions
│   ├── CommerceCore.Infrastructure.Data/ # EF Core 8 (SQL Server), 3 Migrations, Repositories, Multi-Tenant Seeder
│   ├── CommerceCore.Infrastructure.AI/   # Microsoft.Extensions.AI Pipeline, Agents, Extraction, RAG, Caching, Retry
│   └── CommerceCore.API/                 # ASP.NET Core 8 Host, REST, SignalR (/hubs/copilot), MCP (/mcp), JWT Auth
├── tests/
│   └── CommerceCore.AI.Evaluations/      # xUnit unit tests & evaluation harness foundation
├── client/                               # Angular 21 Standalone App (Signals, Tailwind v4, EN/AR RTL, SignalR)
├── docker-compose.yml                    # SQL Server 2022 + Qdrant (Redis commented out for future scaling)
└── .env.example                          # Local Docker environment variable template
```

| Layer | Technology / Package | Version (`.csproj` / `package.json`) |
| :--- | :--- | :--- |
| **Backend Framework** | .NET / ASP.NET Core | `net8.0` |
| **CQRS & Validation** | `MediatR` / `FluentValidation` | `12.4.1` / `11.11.0` |
| **Database & ORM** | SQL Server 2022 / LocalDB, `Microsoft.EntityFrameworkCore.SqlServer`, `dotnet-ef` | `8.0.11` |
| **Vector Store** | Qdrant (`qdrant/qdrant:latest`), `Qdrant.Client` (gRPC) | `1.20.0` |
| **AI SDK & Models** | `Microsoft.Extensions.AI`, `Microsoft.Extensions.AI.OpenAI` (Gemini: `gemini-3.5-flash-lite`, `gemini-embedding-001` @ 768 dims) | `11.0.1` |
| **MCP Server** | `ModelContextProtocol.AspNetCore` | `2.4.1` |
| **Auth, Caching & Docs** | `Microsoft.AspNetCore.Authentication.JwtBearer` (`8.0.11`), `Microsoft.Extensions.Caching.Memory` (`8.0.1`), `PdfPig` (`0.1.16`), `Swashbuckle.AspNetCore` (`6.9.0`) | Listed inline |
| **Testing** | `xUnit` (`2.5.3`), `Microsoft.NET.Test.Sdk` (`17.8.0`), `coverlet.collector` (`6.0.0`) | Listed inline |
| **Frontend** | Angular (`@angular/core`, `@angular/cli`, `@angular/build`), TypeScript (`~5.9.2`) | `^21.1.0` (`CLI ^21.1.4`) |
| **UI & Realtime** | Tailwind CSS (`^4.3.5`), `@microsoft/signalr` (`^11.0.0`), `rxjs` (`~7.8.0`) | Listed inline |

---

## Quick Start Guide

### 1. Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download) (or newer compatible SDK)
- [Node.js](https://nodejs.org/) (v20+) & npm
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (for SQL Server 2022 & Qdrant)
- A Google Gemini API key (OpenAI-compatible endpoint)

### 2. Configure Secrets & Local Environment
Never commit real secrets. Copy the templates and set local credentials via `.env` and `dotnet user-secrets`:

```bash
# Docker environment file (ignored by Git)
cp .env.example .env
# Edit .env and set a strong MSSQL_SA_PASSWORD

# Optional local ASP.NET Core dev config (ignored by Git)
cp src/CommerceCore.API/appsettings.Example.json src/CommerceCore.API/appsettings.Development.json

# Store API key & JWT signing secret safely in dotnet user-secrets
dotnet user-secrets set "AiSettings:ApiKey" "YOUR_GEMINI_API_KEY" --project src/CommerceCore.API
dotnet user-secrets set "Jwt:SecretKey" "YOUR_JWT_SECRET_AT_LEAST_32_CHARS_LONG" --project src/CommerceCore.API
```

*(If running against Docker SQL Server instead of Windows LocalDB, also set `ConnectionStrings:DefaultConnection` in `user-secrets` or `appsettings.Development.json`.)*

### 3. Start Infrastructure (SQL Server 2022 + Qdrant)
```bash
docker compose up -d
```
- **SQL Server 2022:** `localhost:1433`
- **Qdrant HTTP Dashboard:** `http://localhost:6333/dashboard`
- **Qdrant gRPC:** `localhost:6334`

### 4. Run the .NET 8 API
```bash
dotnet run --project src/CommerceCore.API
```
- **API Base URL:** `http://localhost:5080`
- **Swagger UI:** `http://localhost:5080/swagger`
- **Health Check:** `http://localhost:5080/health`
- **SignalR Hub:** `http://localhost:5080/hubs/copilot`
- **MCP Endpoint:** `http://localhost:5080/mcp` *(requires JWT Bearer token)*

In `Development`, `CommerceDbSeeder` automatically applies EF Core migrations and seeds 2 tenants (*Delta Trading & Distribution* and *CairoTech Store*), 3 RBAC demo roles (`Admin`, `BranchManager`, `Cashier`), suppliers, price agreements, orders, and a sample invoice.

Index the product catalog vectors into Qdrant for hybrid WhatsApp order matching:
```bash
curl -X POST http://localhost:5080/api/ai/sync-product-catalog
```

### 5. Run the Angular Frontend
```bash
cd client
npm install
npm start
```
Open **`http://localhost:4200`**. Use the top-bar selectors to switch Tenants, RBAC Roles, Language (`EN` / `AR` RTL), and Theme (`Light` / `Dark`).
- **Try Invoice Auditing:** Navigate to **Smart Intake**, select *Delta Trading & Distribution*, and upload [`Example_Of_Supplier_Invoice_INV-NILE-2026-9104.pdf`](docs/assets/Example_Of_Supplier_Invoice_INV-NILE-2026-9104.pdf) once to inspect live discrepancy detection—then upload it a second time to verify HTTP `409 Conflict` duplicate protection.

### 6. Mint a Development JWT & Connect MCP Clients

Generate a tenant-scoped JWT in `Development`:
```bash
curl -X POST http://localhost:5080/api/auth/dev-token \
  -H "Content-Type: application/json" \
  -d '{"role":"Admin","tenantId":"11111111-1111-1111-1111-111111111111"}'
```

#### Option A — MCP Inspector
```bash
npx @modelcontextprotocol/inspector
```
1. Select **Transport Type:** `Streamable HTTP`
2. Enter **URL:** `http://localhost:5080/mcp`
3. Add **Header:** `Authorization: Bearer <YOUR_JWT_TOKEN>`
4. Click **Connect** to test Tools, Resources (`commercecore://tenant/profile`), and Prompts (`daily_executive_briefing`).

#### Option B — Claude Desktop (`claude_desktop_config.json`)
```json
{
  "mcpServers": {
    "commercecore-ai": {
      "command": "npx",
      "args": [
        "-y",
        "mcp-remote",
        "http://localhost:5080/mcp",
        "--header",
        "Authorization: Bearer <YOUR_JWT_TOKEN>"
      ]
    }
  }
}
```
Restart Claude Desktop and try running the **`daily_executive_briefing`** prompt or asking it to audit recent invoice discrepancies and queue a Purchase Order proposal for approval in the Angular UI.

---

## License

Portfolio & demonstration repository. Add your preferred license file (e.g., MIT) before external redistribution.

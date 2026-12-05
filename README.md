# CommerceCore.AI — Pluggable Multi-Tenant AI Sidecar Engine

Foundational Clean Architecture + CQRS skeleton for **CommerceCore.AI**, designed to attach as a multi-tenant AI sidecar to **B2B ERP/Distribution** systems and **E-Commerce** platforms.

> **Architecture Constraint:** Zero AI/LLM/Vector/Cache SDKs are installed in this foundational skeleton. Clean contracts live in `CommerceCore.Application/Interfaces/AI` and stubbed implementations live in `CommerceCore.Infrastructure.AI` with explicit `// TODO: Phase X` markers ready for incremental implementation.

---

## 1. Solution Structure

```text
CommerceCore.AI.sln
├── src/
│   ├── CommerceCore.Domain               # Entities, Enums, Value Objects (Zero external dependencies)
│   ├── CommerceCore.Application          # CQRS (MediatR), FluentValidation, DTOs, Repo & AI Interfaces, Discrepancy Math
│   ├── CommerceCore.Infrastructure.Data  # EF Core 8 (SQL Server), Migrations, Repositories, Multi-Tenant Seeder
│   ├── CommerceCore.Infrastructure.AI    # Stub AI Services + Extraction/, Rag/, Agents/, Mcp/, Caching/, Guardrails/
│   └── CommerceCore.API                  # ASP.NET Core 8 Web API, JWT + RBAC, Swagger, CORS, SignalR (/hubs/copilot)
├── tests/
│   └── CommerceCore.AI.Evaluations       # xUnit test project ready for Phase 4 AI Evaluation suites
├── client/                               # Angular (Standalone Signals) + Tailwind CSS Dark-Mode Console
└── docker-compose.yml                    # SQL Server 2022 active; Qdrant (Phase 2) & Redis (Phase 4) commented out
```

---

## 2. Quick Start Commands

### Step 1 — Run the .NET 8 Web API (Uses Windows `MSSQLLocalDB` — Auto-Migrates & Seeds)
```bash
dotnet run --project src/CommerceCore.API
```
- **API Base URL:** `http://localhost:5080`
- **Swagger UI:** `http://localhost:5080/swagger`
- **SignalR Hub:** `http://localhost:5080/hubs/copilot`
- *(Optional: If you prefer running SQL Server 2022 inside Docker instead of `MSSQLLocalDB`, run `docker compose up -d` and swap `DockerSqlConnection` into `DefaultConnection` in `src/CommerceCore.API/appsettings.Development.json`.)*

### Step 2 — Run the Angular Enterprise Dashboard
```bash
cd client
npx ng serve --open
```
- **Frontend URL:** `http://localhost:4200`

---

## 3. Seeded Multi-Tenant Data & Demo RBAC Roles

On first startup in `Development`, `CommerceDbSeeder` automatically applies EF Core migrations and seeds:

### Tenants (`X-Tenant-Id` Switcher in Top Bar)
1. **Delta Trading & Distribution (`B2B_ERP`)** — `11111111-1111-1111-1111-111111111111`
   - 2 Branches (`Cairo Branch`, `Alexandria Branch`), 3 Suppliers, 15 Industrial SKUs (including `SKU-1042-PRO` and 3 low-stock items below `ReorderLevel`), 12 active `SupplierPriceAgreements`, sample `SupplierInvoice`, and B2B orders.
2. **CairoTech Store (`ECommerce`)** — `22222222-2222-2222-2222-222222222222`
   - 1 Fulfillment Warehouse, 15 Electronics SKUs, 5 customer orders (`Web` & `WhatsApp`), supplier agreements, and RMA policies.

### Demo RBAC Roles (Top Bar Role Switcher via `POST /api/auth/dev-token`)
- `Admin` (`admin@commercecore.ai`) — Full access including Knowledge upload & HITL approvals.
- `BranchManager` (`manager@commercecore.ai`) — Full branch operations, Knowledge upload & HITL approvals.
- `Cashier` (`cashier@commercecore.ai`) — Explorer, Intake & Copilot access; blocked (`403 Forbidden`) from approving autonomous agent actions or uploading policies.

---

## 4. Incremental AI Implementation Roadmap (`// TODO: Phase X`)

| Phase | Interface (`Application`) | Stub Location (`Infrastructure.AI`) | Infrastructure |
| :--- | :--- | :--- | :--- |
| **Phase 1** | `IDocumentIntakeService` | `Extraction/StubDocumentIntakeService.cs` | Vision Structured Outputs + Arabic/English WhatsApp Parser |
| **Phase 2** | `IKnowledgeSearchService` | `Rag/StubKnowledgeSearchService.cs` | Uncomment `qdrant` in `docker-compose.yml` + Hybrid Search & Reranking |
| **Phase 3** | `IOperationsAgentService` | `Agents/StubOperationsAgentService.cs` & `Mcp/` | Semantic Kernel Agent + MCP Tools + `PendingAgentAction` HITL |
| **Phase 4** | `IAiGuardrailService` | `Guardrails/StubAiGuardrailService.cs` & `Caching/` | Uncomment `redis` in `docker-compose.yml` + Guardrails + `tests/CommerceCore.AI.Evaluations` |

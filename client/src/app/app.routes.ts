import { Routes } from '@angular/router';
import { BusinessExplorerComponent } from './pages/business-explorer/business-explorer.component';
import { SmartIntakeComponent } from './pages/smart-intake/smart-intake.component';
import { KnowledgeCopilotComponent } from './pages/knowledge-copilot/knowledge-copilot.component';
import { ApprovalQueueComponent } from './pages/approval-queue/approval-queue.component';
import { AiOpsDashboardComponent } from './pages/ai-ops-dashboard/ai-ops-dashboard.component';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'explorer' },
  { path: 'explorer', component: BusinessExplorerComponent, title: 'Business Data Explorer — CommerceCore.AI' },
  { path: 'intake', component: SmartIntakeComponent, title: 'Smart Intake (Phase 1) — CommerceCore.AI' },
  { path: 'knowledge', component: KnowledgeCopilotComponent, title: 'Knowledge & Copilot (Phase 2) — CommerceCore.AI' },
  { path: 'approvals', component: ApprovalQueueComponent, title: 'Approval Queue (Phase 3) — CommerceCore.AI' },
  { path: 'ai-ops', component: AiOpsDashboardComponent, title: 'AI Ops & ROI (Phase 4) — CommerceCore.AI' },
  { path: '**', redirectTo: 'explorer' }
];

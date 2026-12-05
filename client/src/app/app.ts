import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { TranslatePipe } from './core/pipes/translate.pipe';
import { I18nService } from './core/services/i18n.service';
import { DemoRole, SessionService } from './core/services/session.service';
import { ThemeService } from './core/services/theme.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, FormsModule, TranslatePipe],
  templateUrl: './app.html'
})
export class App {
  readonly session = inject(SessionService);
  readonly themeService = inject(ThemeService);
  readonly i18n = inject(I18nService);
  readonly roles: DemoRole[] = ['Admin', 'BranchManager', 'Cashier'];

  onTenantChange(tenantId: string): void {
    void this.session.switchTenant(tenantId);
  }

  onRoleChange(role: DemoRole): void {
    void this.session.switchRole(role);
  }

  formatModeLabel(mode: string | undefined): string {
    if (!mode) return '';
    return this.i18n.t(`mode.${mode}`);
  }
}

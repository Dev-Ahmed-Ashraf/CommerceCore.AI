import { Injectable, computed, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { DevTokenResponseDto, TenantDto } from '../models/api.models';

export type DemoRole = 'Admin' | 'BranchManager' | 'Cashier';

@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiBaseUrl;

  private readonly storageTenantKey = 'cc_tenant_id';
  private readonly storageRoleKey = 'cc_demo_role';
  private readonly storageTokenKey = 'cc_jwt_token';

  readonly tenants = signal<TenantDto[]>([]);
  readonly activeTenantId = signal<string>(
    localStorage.getItem(this.storageTenantKey) ?? '11111111-1111-1111-1111-111111111111'
  );
  readonly activeRole = signal<DemoRole>(
    (localStorage.getItem(this.storageRoleKey) as DemoRole) ?? 'Admin'
  );
  readonly accessToken = signal<string | null>(localStorage.getItem(this.storageTokenKey));
  readonly currentUserName = signal<string>('Omar Hassan');
  readonly currentUserEmail = signal<string>('admin@commercecore.ai');
  readonly isReady = signal<boolean>(false);
  readonly apiError = signal<string | null>(null);

  /** Increments every time tenant or role changes so active views reactively reload. */
  readonly contextRevision = signal<number>(0);

  readonly activeTenant = computed<TenantDto | undefined>(() =>
    this.tenants().find((t) => t.id === this.activeTenantId()) ?? this.tenants()[0]
  );

  async initialize(): Promise<void> {
    try {
      this.apiError.set(null);
      const loadedTenants = await firstValueFrom(
        this.http.get<TenantDto[]>(`${this.baseUrl}/api/tenants`)
      );
      this.tenants.set(loadedTenants);

      if (loadedTenants.length > 0 && !loadedTenants.some((t) => t.id === this.activeTenantId())) {
        this.activeTenantId.set(loadedTenants[0].id);
        localStorage.setItem(this.storageTenantKey, loadedTenants[0].id);
      }

      await this.issueDevToken(this.activeRole(), this.activeTenantId());
      this.isReady.set(true);
      this.contextRevision.update((v) => v + 1);
    } catch {
      this.apiError.set(
        'Cannot reach CommerceCore.AI API at http://localhost:5080. Start SQL Server & run dotnet run in src/CommerceCore.API.'
      );
      this.isReady.set(true);
    }
  }

  async switchTenant(tenantId: string): Promise<void> {
    if (tenantId === this.activeTenantId()) return;
    this.activeTenantId.set(tenantId);
    localStorage.setItem(this.storageTenantKey, tenantId);
    await this.issueDevToken(this.activeRole(), tenantId);
    this.contextRevision.update((v) => v + 1);
  }

  async switchRole(role: DemoRole): Promise<void> {
    if (role === this.activeRole() && this.accessToken()) return;
    this.activeRole.set(role);
    localStorage.setItem(this.storageRoleKey, role);
    await this.issueDevToken(role, this.activeTenantId());
    this.contextRevision.update((v) => v + 1);
  }

  private async issueDevToken(role: DemoRole, tenantId: string): Promise<void> {
    const res = await firstValueFrom(
      this.http.post<DevTokenResponseDto>(`${this.baseUrl}/api/auth/dev-token`, {
        role,
        tenantId
      })
    );
    this.accessToken.set(res.accessToken);
    this.currentUserName.set(res.fullName);
    this.currentUserEmail.set(res.email);
    localStorage.setItem(this.storageTokenKey, res.accessToken);
  }
}

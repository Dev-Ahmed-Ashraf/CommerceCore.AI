import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { SessionService } from '../services/session.service';

export const authTenantInterceptor: HttpInterceptorFn = (req, next) => {
  // Skip token loop on dev-token / tenants bootstrap endpoints
  if (req.url.includes('/api/auth/dev-token') || req.url.endsWith('/api/tenants')) {
    return next(req);
  }

  const session = inject(SessionService);
  const token = session.accessToken();
  const tenantId = session.activeTenantId();

  let headers = req.headers.set('X-Tenant-Id', tenantId);
  if (token) {
    headers = headers.set('Authorization', `Bearer ${token}`);
  }

  return next(req.clone({ headers }));
};

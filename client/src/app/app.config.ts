import { APP_INITIALIZER, ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { routes } from './app.routes';
import { authTenantInterceptor } from './core/interceptors/auth-tenant.interceptor';
import { SessionService } from './core/services/session.service';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    provideHttpClient(withInterceptors([authTenantInterceptor])),
    {
      provide: APP_INITIALIZER,
      multi: true,
      deps: [SessionService],
      useFactory: (session: SessionService) => () => session.initialize()
    }
  ]
};

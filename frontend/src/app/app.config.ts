import { provideHttpClient, withFetch, withInterceptors, withXsrfConfiguration } from '@angular/common/http';
import { ApplicationConfig, inject, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';

import { ConversationStore } from './advisor/conversation.store';
import { HistoryStore } from './advisor/history.store';
import { routes } from './app.routes';
import { CatalogApi } from './core/api/catalog-api';
import { authInterceptor } from './core/auth/auth.interceptor';
import { AuthStore } from './core/auth/auth.store';
import { SESSION_SCOPED } from './core/auth/session-reset';
import { CategoryCovers } from './store/category-covers';
import { CategoryStore } from './store/category.store';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Route and query parameters arrive as component inputs (slug, variant, from).
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(
      withFetch(),
      withInterceptors([authInterceptor]),
      // The server's anti-forgery pair: Angular copies the XSRF-TOKEN cookie into this header on state-changing calls.
      withXsrfConfiguration({ cookieName: 'XSRF-TOKEN', headerName: 'X-XSRF-TOKEN' }),
    ),
    // Who is signed in, asked once before the first render: no store content before the answer.
    provideAppInitializer(() => inject(AuthStore).init()),
    // Everything that holds a user's data is reset when the user changes.
    { provide: SESSION_SCOPED, useExisting: ConversationStore, multi: true },
    { provide: SESSION_SCOPED, useExisting: HistoryStore, multi: true },
    { provide: SESSION_SCOPED, useExisting: CatalogApi, multi: true },
    { provide: SESSION_SCOPED, useExisting: CategoryStore, multi: true },
    { provide: SESSION_SCOPED, useExisting: CategoryCovers, multi: true },
  ],
};

import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';

import { AuthStore } from './auth.store';

/**
 * - 401 from a protected API call: the session ended; the auth state clears the user's data and shows the sign-in screen.
 * - 400 csrf_failed: the anti-forgery token belonged to an older session (e.g. another tab signed in or out); renew it
 *   and send the request once more. Sign-in/out calls handle their own errors.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthStore);
  const isAuthCall = request.url.startsWith('/api/auth/');
  return next(request).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || !request.url.startsWith('/api/')) return throwError(() => error);
      if (error.status === 401 && !isAuthCall) auth.sessionEnded();
      const csrf = error.status === 400 && typeof error.error === 'object' && error.error?.code === 'csrf_failed';
      if (csrf && !request.headers.has('X-Forma-Csrf-Retry')) {
        return from(auth.check()).pipe(
          switchMap(() => next(request.clone({ setHeaders: { 'X-Forma-Csrf-Retry': '1' } }))),
        );
      }
      return throwError(() => error);
    }),
  );
};

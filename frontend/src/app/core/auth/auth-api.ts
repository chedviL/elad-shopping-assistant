import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, timeout } from 'rxjs';

import { DemoAccount, LoginRequest, Session } from './auth.models';

const AUTH_TIMEOUT_MS = 15_000;

/**
 * The sign-in API of .NET. The session lives in an HttpOnly cookie that JavaScript never sees; every state-changing
 * call carries the anti-forgery header, which Angular's HttpClient adds from the XSRF-TOKEN cookie by itself.
 */
@Injectable({ providedIn: 'root' })
export class AuthApi {
  private readonly http = inject(HttpClient);

  /** The current session; also renews the anti-forgery token for the current user. */
  me(): Observable<Session> {
    return this.http.get<Session>('/api/auth/me').pipe(timeout({ first: AUTH_TIMEOUT_MS }));
  }

  login(request: LoginRequest): Observable<Session> {
    return this.http.post<Session>('/api/auth/login', request).pipe(timeout({ first: AUTH_TIMEOUT_MS }));
  }

  logout(): Observable<void> {
    return this.http.post<void>('/api/auth/logout', null).pipe(timeout({ first: AUTH_TIMEOUT_MS }));
  }

  demoAccounts(): Observable<DemoAccount[]> {
    return this.http.get<DemoAccount[]>('/api/auth/demo-accounts').pipe(timeout({ first: AUTH_TIMEOUT_MS }));
  }
}

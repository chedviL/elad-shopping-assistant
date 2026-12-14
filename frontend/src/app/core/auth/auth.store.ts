import { DestroyRef, Injectable, Injector, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, catchError, finalize, firstValueFrom, map, of, tap } from 'rxjs';

import { ApiFailure, toApiFailure } from '../api/api-error';
import { AuthApi } from './auth-api';
import { CurrentUser, Session } from './auth.models';
import { SESSION_SCOPED } from './session-reset';

export type AuthStatus = 'unknown' | 'anonymous' | 'authenticated';
/** Why the sign-in screen is shown, for a short explanation there. */
export type SignedOutReason = 'expired' | 'other-tab' | null;

const CHANNEL = 'forma-auth';

/**
 * The browser's view of the session. The server is the only authority (every API call is checked there); this store only
 * decides what to show: the sign-in screen or the store. It never keeps a token or a password: the session is an HttpOnly
 * cookie. On sign-out, an expired session or an account switch in another tab, every user-scoped store is reset.
 */
@Injectable({ providedIn: 'root' })
export class AuthStore {
  private readonly api = inject(AuthApi);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);

  readonly status = signal<AuthStatus>('unknown');
  readonly user = signal<CurrentUser | null>(null);
  readonly signedOutReason = signal<SignedOutReason>(null);
  readonly signingOut = signal(false);
  readonly isAuthenticated = computed(() => this.status() === 'authenticated');

  private readonly channel: BroadcastChannel | null =
    typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel(CHANNEL);
  private checking: Promise<void> | null = null;

  constructor() {
    // Another tab signed in or out: check the shared cookie's session and follow it.
    this.channel?.addEventListener('message', () => void this.recheck('other-tab'));
    inject(DestroyRef).onDestroy(() => this.channel?.close());
  }

  /** Runs once before the first screen (app initializer): no store content is shown before the answer. */
  init(): Promise<void> {
    return this.check();
  }

  /** Asks the server who is signed in (also renews the anti-forgery token). A failure counts as signed out. */
  check(): Promise<void> {
    this.checking ??= firstValueFrom(
      this.api.me().pipe(
        tap((session) => this.apply(session)),
        map(() => undefined),
        catchError(() => {
          this.apply({ authenticated: false, user: null });
          return of(undefined);
        }),
        finalize(() => (this.checking = null)),
      ),
    );
    return this.checking;
  }

  /** Signs in through the server. Errors are returned to the form (never thrown). */
  login(email: string, password: string): Observable<ApiFailure | null> {
    return this.api.login({ email, password }).pipe(
      tap((session) => {
        this.signedOutReason.set(null);
        this.apply(session, true);
        this.broadcast();
      }),
      map(() => null),
      catchError((error: unknown) => of(toApiFailure(error))),
    );
  }

  /** Ends the session on the server, then clears every trace of the user here, whatever the server answered. */
  logout(): void {
    if (this.signingOut()) return;
    this.signingOut.set(true);
    this.resetUserData(null); // immediately: no personal data stays on screen while the request runs
    this.api
      .logout()
      .pipe(
        catchError(() => of(undefined)),
        finalize(() => this.signingOut.set(false)),
      )
      .subscribe(() => {
        this.signedOutReason.set(null);
        this.apply({ authenticated: false, user: null });
        this.broadcast();
        void this.check(); // a fresh anti-forgery token for the next sign-in
      });
  }

  /** A protected call answered 401: the session ended (expired, revoked elsewhere). */
  sessionEnded(): void {
    if (this.status() !== 'authenticated') return;
    this.signedOutReason.set('expired');
    this.apply({ authenticated: false, user: null });
    void this.check();
  }

  private async recheck(reason: SignedOutReason): Promise<void> {
    const before = this.user()?.email ?? null;
    await this.check();
    const after = this.user()?.email ?? null;
    if (before !== null && after === null) this.signedOutReason.set(reason);
  }

  /** freshSignIn: an explicit sign-in, which opens the store clean (a reload of a running session keeps its conversation). */
  private apply(session: Session, freshSignIn = false): void {
    const previous = this.user()?.email ?? null;
    const next = session.authenticated && session.user ? session.user : null;
    if ((next?.email ?? null) !== previous || this.status() === 'unknown' || (freshSignIn && next))
      this.resetUserData(next?.email ?? null, freshSignIn);
    this.user.set(next);
    this.status.set(next ? 'authenticated' : 'anonymous');
    const onLogin = this.router.url.startsWith('/login');
    if (!next && !onLogin && this.router.navigated) void this.router.navigateByUrl('/login');
    if (next && onLogin) void this.router.navigateByUrl(safeNext(this.router.parseUrl(this.router.url).queryParams['next']));
  }

  private resetUserData(email: string | null, freshSignIn = false): void {
    for (const scoped of this.injector.get(SESSION_SCOPED, [])) scoped.resetForUser(email, freshSignIn);
  }

  private broadcast(): void {
    this.channel?.postMessage('changed');
  }
}

/** Only an in-app path ("/c/shoes"), never another origin ("//evil", "https://..."). */
export function safeNext(value: unknown): string {
  return typeof value === 'string' && value.startsWith('/') && !value.startsWith('//') && !value.startsWith('/\\') ? value : '/';
}

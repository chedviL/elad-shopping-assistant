import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, Injectable } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { ConversationStore } from '../../advisor/conversation.store';
import { HistoryStore } from '../../advisor/history.store';
import { CONVERSATION_ID } from '../../testing/fixtures';
import { requireSignedIn, requireSignedOut } from './auth.guard';
import { authInterceptor } from './auth.interceptor';
import { AuthStore, safeNext } from './auth.store';
import { SESSION_SCOPED, SessionScoped } from './session-reset';

@Component({ template: 'store' })
class StorePage {}
@Component({ template: 'login' })
class LoginStub {}

@Injectable({ providedIn: 'root' })
class Probe implements SessionScoped {
  readonly calls: (string | null)[] = [];
  resetForUser(email: string | null): void {
    this.calls.push(email);
  }
}

const SIGNED_IN = (email: string) => ({ authenticated: true, user: { email } });
const SIGNED_OUT = { authenticated: false, user: null };

describe('auth (browser side)', () => {
  let http: HttpTestingController;
  let auth: AuthStore;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'login', canMatch: [requireSignedOut], component: LoginStub },
          { path: '', canMatch: [requireSignedIn], children: [{ path: '', component: StorePage }, { path: 'c/:slug', component: StorePage }] },
          { path: '**', redirectTo: 'login' },
        ]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        { provide: SESSION_SCOPED, useExisting: Probe, multi: true },
        { provide: SESSION_SCOPED, useExisting: ConversationStore, multi: true },
        { provide: SESSION_SCOPED, useExisting: HistoryStore, multi: true },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthStore);
  });

  afterEach(() => http.verify());

  async function init(session: object): Promise<void> {
    const done = auth.init();
    http.expectOne('/api/auth/me').flush(session);
    await done;
  }

  it('asks the server once on start; until then the status is unknown (no store flash)', async () => {
    expect(auth.status()).toBe('unknown');
    const first = auth.init();
    const second = auth.check(); // deduplicated
    http.expectOne('/api/auth/me').flush(SIGNED_IN('demo1@forma.example'));
    await Promise.all([first, second]);
    expect(auth.status()).toBe('authenticated');
    expect(auth.user()).toEqual({ email: 'demo1@forma.example' });
  });

  it('a failed check counts as signed out', async () => {
    const done = auth.init();
    http.expectOne('/api/auth/me').flush(null, { status: 500, statusText: 'Error' });
    await done;
    expect(auth.status()).toBe('anonymous');
  });

  it('guards: signed out → the sign-in screen with the requested page in next; signed in → the store', async () => {
    await init(SIGNED_OUT);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/c/shoes');
    expect(TestBed.inject(Router).url).toBe('/login?next=%2Fc%2Fshoes');
    expect(harness.routeNativeElement?.textContent).toBe('login');
  });

  it('guards: a signed-in user never sees the sign-in screen', async () => {
    await init(SIGNED_IN('demo1@forma.example'));
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/login');
    expect(TestBed.inject(Router).url).toBe('/');
    expect(harness.routeNativeElement?.textContent).toBe('store');
  });

  it('login: through the server, resets user data, goes to the requested page; a failure is returned, not thrown', async () => {
    await init(SIGNED_OUT);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/c/shoes');

    let failure: unknown = 'none';
    auth.login('demo1@forma.example', 'wrong').subscribe((f) => (failure = f));
    const bad = http.expectOne('/api/auth/login');
    expect(bad.request.method).toBe('POST');
    expect(bad.request.body).toEqual({ email: 'demo1@forma.example', password: 'wrong' });
    bad.flush({ code: 'invalid_credentials' }, { status: 401, statusText: 'Unauthorized' });
    expect(failure).toMatchObject({ status: 401, code: 'invalid_credentials' });
    expect(auth.status()).toBe('anonymous');

    auth.login('demo1@forma.example', 'FormaDemo1!').subscribe((f) => (failure = f));
    http.expectOne('/api/auth/login').flush(SIGNED_IN('demo1@forma.example'));
    await harness.fixture.whenStable();
    expect(failure).toBeNull();
    expect(auth.user()?.email).toBe('demo1@forma.example');
    expect(TestBed.inject(Probe).calls.at(-1)).toBe('demo1@forma.example');
    expect(TestBed.inject(Router).url).toBe('/c/shoes');
  });

  it('logout: clears the user data at once, tells the server, and ends on the sign-in screen', async () => {
    localStorage.setItem('forma.conversationId:demo1@forma.example', CONVERSATION_ID);
    await init(SIGNED_IN('demo1@forma.example'));
    const conversation = TestBed.inject(ConversationStore);
    expect(conversation.conversationId()).toBe(CONVERSATION_ID); // this user's last conversation
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/');

    auth.logout();
    expect(conversation.conversationId()).toBeNull(); // before the server answered
    expect(auth.signingOut()).toBe(true);
    http.expectOne('/api/auth/logout').flush(null, { status: 204, statusText: 'No Content' });
    http.expectOne('/api/auth/me').flush(SIGNED_OUT); // fresh anti-forgery token
    await harness.fixture.whenStable();
    expect(auth.status()).toBe('anonymous');
    expect(TestBed.inject(Router).url).toBe('/login');
    expect(localStorage.getItem('forma.conversationId:demo1@forma.example')).toBeNull();
  });

  it('logout still signs out here when the server cannot be reached', async () => {
    await init(SIGNED_IN('demo1@forma.example'));
    auth.logout();
    http.expectOne('/api/auth/logout').error(new ProgressEvent('error'));
    http.expectOne('/api/auth/me').flush(SIGNED_OUT);
    expect(auth.status()).toBe('anonymous');
    expect(auth.user()).toBeNull();
  });

  it('a 401 from a protected call ends the session here with the "expired" explanation', async () => {
    await init(SIGNED_IN('demo1@forma.example'));
    TestBed.inject(HttpClient).get('/api/conversations').subscribe({ error: () => undefined });
    http.expectOne('/api/conversations').flush({ code: 'not_authenticated' }, { status: 401, statusText: 'Unauthorized' });
    expect(auth.status()).toBe('anonymous');
    expect(auth.signedOutReason()).toBe('expired');
    http.expectOne('/api/auth/me').flush(SIGNED_OUT);
  });

  it('a stale anti-forgery token is renewed and the request sent once more (never twice)', async () => {
    await init(SIGNED_IN('demo1@forma.example'));
    let status = 0;
    TestBed.inject(HttpClient)
      .delete('/api/conversations/x', { observe: 'response' })
      .subscribe({ next: (r) => (status = r.status), error: (e) => (status = e.status) });
    http.expectOne('/api/conversations/x').flush({ code: 'csrf_failed' }, { status: 400, statusText: 'Bad Request' });
    http.expectOne('/api/auth/me').flush(SIGNED_IN('demo1@forma.example'));
    await Promise.resolve();
    const retry = http.expectOne('/api/conversations/x');
    expect(retry.request.headers.get('X-Forma-Csrf-Retry')).toBe('1');
    retry.flush({ code: 'csrf_failed' }, { status: 400, statusText: 'Bad Request' });
    expect(status).toBe(400);
    http.expectNone('/api/conversations/x');
  });

  it('switching users (another tab) drops the conversation, saved id and history of the previous user', async () => {
    localStorage.setItem('forma.conversationId:demo1@forma.example', CONVERSATION_ID);
    localStorage.setItem('forma.conversationId', CONVERSATION_ID); // a Phase 5 (anonymous) id: never reused
    await init(SIGNED_IN('demo1@forma.example'));
    const conversation = TestBed.inject(ConversationStore);
    const history = TestBed.inject(HistoryStore);
    history.items.set([{ id: CONVERSATION_ID, title: 'של משתמש 1', createdAt: '', updatedAt: '', messageCount: 2 }]);
    expect(localStorage.getItem('forma.conversationId')).toBeNull();

    // Another tab signed in as demo2: the shared cookie now belongs to demo2.
    const check = auth.check();
    http.expectOne('/api/auth/me').flush(SIGNED_IN('demo2@forma.example'));
    await check;
    expect(conversation.conversationId()).toBeNull();
    expect(history.items()).toEqual([]);
    expect(localStorage.getItem('forma.conversationId:demo1@forma.example')).toBeNull(); // nothing of demo1 stays
  });

  it('a fresh sign-in opens the store clean: the saved conversation is not reopened (shared demo accounts)', async () => {
    localStorage.setItem('forma.conversationId:demo1@forma.example', CONVERSATION_ID);
    await init(SIGNED_OUT);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/login');

    auth.login('demo1@forma.example', 'FormaDemo1!').subscribe();
    http.expectOne('/api/auth/login').flush(SIGNED_IN('demo1@forma.example'));
    await harness.fixture.whenStable();
    const conversation = TestBed.inject(ConversationStore);
    expect(TestBed.inject(Router).url).toBe('/');
    expect(conversation.conversationId()).toBeNull();
    expect(localStorage.getItem('forma.conversationId:demo1@forma.example')).toBeNull(); // a reload after it stays clean
    conversation.restore();
    http.expectNone(`/api/conversations/${CONVERSATION_ID}`); // the conversation itself stays on the server (history)
  });

  it('a reload of a running session keeps its conversation', async () => {
    localStorage.setItem('forma.conversationId:demo1@forma.example', CONVERSATION_ID);
    await init(SIGNED_IN('demo1@forma.example'));
    expect(TestBed.inject(ConversationStore).conversationId()).toBe(CONVERSATION_ID);
    expect(localStorage.getItem('forma.conversationId:demo1@forma.example')).toBe(CONVERSATION_ID);
  });

  it('safeNext accepts only in-app paths', () => {
    expect(safeNext('/c/shoes')).toBe('/c/shoes');
    expect(safeNext('//evil.example')).toBe('/');
    expect(safeNext('/\\evil.example')).toBe('/');
    expect(safeNext('https://evil.example')).toBe('/');
    expect(safeNext(undefined)).toBe('/');
  });
});

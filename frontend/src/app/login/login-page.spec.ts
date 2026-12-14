import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { AuthStore } from '../core/auth/auth.store';
import { LoginPage, loginErrorText } from './login-page';

const DEMO = [
  { label: 'חשבון הדגמה 1', email: 'demo1@forma.example', password: 'FormaDemo1!' },
  { label: 'חשבון הדגמה 2', email: 'demo2@forma.example', password: 'FormaDemo2!' },
];

describe('LoginPage', () => {
  let fixture: ComponentFixture<LoginPage>;
  let http: HttpTestingController;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [LoginPage],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(LoginPage);
    fixture.detectChanges();
    http.expectOne('/api/auth/demo-accounts').flush(DEMO);
    fixture.detectChanges();
    await fixture.whenStable();
  });

  afterEach(() => http.verify());

  const el = () => fixture.nativeElement as HTMLElement;
  const input = (name: string) => el().querySelector<HTMLInputElement>(`input[name="${name}"]`)!;
  const type = async (name: string, value: string) => {
    input(name).value = value;
    input(name).dispatchEvent(new Event('input'));
    fixture.detectChanges();
    await fixture.whenStable();
  };
  const submit = () => {
    el().querySelector('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
  };

  it('has the fields a password manager expects, and shows the demo accounts with the disclaimer', () => {
    expect(input('email').getAttribute('autocomplete')).toBe('username');
    expect(input('email').type).toBe('email');
    expect(input('password').getAttribute('autocomplete')).toBe('current-password');
    expect(input('password').type).toBe('password');
    const cards = el().querySelectorAll('.demo__card');
    expect(cards.length).toBe(2);
    expect(cards[0].textContent).toContain('demo1@forma.example');
    expect(cards[0].textContent).toContain('FormaDemo1!');
    expect(el().textContent).toContain('חשבונות ההדגמה משותפים למבקרים. אין להזין מידע אישי או רגיש.');
  });

  it('"fill" only fills the form; signing in still goes through the server', async () => {
    el().querySelectorAll<HTMLButtonElement>('.demo__card button')[1].click();
    fixture.detectChanges();
    await fixture.whenStable();
    expect(input('email').value).toBe('demo2@forma.example');
    expect(input('password').value).toBe('FormaDemo2!');
    http.expectNone('/api/auth/login');

    submit();
    const req = http.expectOne('/api/auth/login');
    expect(req.request.body).toEqual({ email: 'demo2@forma.example', password: 'FormaDemo2!' });
    expect(el().querySelector('button[type="submit"]')!.textContent).toContain('מתחבר…');
    req.flush({ authenticated: true, user: { email: 'demo2@forma.example' } });
    expect(TestBed.inject(AuthStore).user()?.email).toBe('demo2@forma.example');
  });

  it('validates before sending: empty and malformed email, empty password', async () => {
    submit();
    expect(el().textContent).toContain('יש להזין כתובת דוא״ל.');
    await type('email', 'not-an-email');
    submit();
    expect(el().textContent).toContain('כתובת הדוא״ל אינה תקינה.');
    await type('email', 'demo1@forma.example');
    submit();
    expect(el().textContent).toContain('יש להזין סיסמה.');
    http.expectNone('/api/auth/login');
  });

  it('a wrong password shows one generic message and clears the password', async () => {
    await type('email', 'demo1@forma.example');
    await type('password', 'wrong');
    submit();
    http.expectOne('/api/auth/login').flush({ code: 'invalid_credentials' }, { status: 401, statusText: 'Unauthorized' });
    fixture.detectChanges();
    await fixture.whenStable();
    expect(el().querySelector('[data-login-error]')?.textContent).toContain('פרטי ההתחברות אינם נכונים.');
    expect(input('password').value).toBe('');
  });

  it('show/hide password toggles the field type with a labelled button', () => {
    const toggle = el().querySelector<HTMLButtonElement>('.field__toggle')!;
    expect(toggle.getAttribute('aria-label')).toBe('הצגת הסיסמה');
    toggle.click();
    fixture.detectChanges();
    expect(input('password').type).toBe('text');
    expect(toggle.getAttribute('aria-pressed')).toBe('true');
  });

  it('maps each failure to Hebrew text without revealing which detail was wrong', () => {
    const f = (status: number, retryAfterSeconds: number | null = null) =>
      loginErrorText({ status, code: null, correlationId: null, retryAfterSeconds, outcomeUnknown: false });
    expect(f(401)).toBe('פרטי ההתחברות אינם נכונים.');
    expect(f(429, 30)).toContain('30 שניות');
    expect(f(0)).toContain('אין חיבור');
    expect(f(500)).toContain('לא הצליחה');
  });
});

describe('LoginPage without demo accounts', () => {
  it('shows no demo section when the server has them switched off', () => {
    TestBed.configureTestingModule({
      imports: [LoginPage],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(LoginPage);
    fixture.detectChanges();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/demo-accounts').flush(null, { status: 404, statusText: 'Not Found' });
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelector('.demo')).toBeNull();
  });
});

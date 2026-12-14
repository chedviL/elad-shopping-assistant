import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { catchError, of } from 'rxjs';

import { ApiFailure } from '../core/api/api-error';
import { AuthApi } from '../core/auth/auth-api';
import { DemoAccount } from '../core/auth/auth.models';
import { AuthStore } from '../core/auth/auth.store';
import { Icon } from '../shared/icon';

/** What the form shows for each failure. One text for a wrong email or password: never which of the two was wrong. */
export function loginErrorText(failure: ApiFailure): string {
  if (failure.status === 401) return 'פרטי ההתחברות אינם נכונים.';
  if (failure.status === 429) {
    const wait = failure.retryAfterSeconds;
    return wait ? `נעשו יותר מדי ניסיונות התחברות. אפשר לנסות שוב בעוד ${wait} שניות.` : 'נעשו יותר מדי ניסיונות התחברות. אפשר לנסות שוב בעוד רגע.';
  }
  if (failure.status === 400) return 'יש לבדוק את כתובת הדוא״ל והסיסמה.';
  if (failure.status === 0) return 'אין חיבור לשרת כרגע. אפשר לנסות שוב.';
  return 'ההתחברות לא הצליחה כרגע. אפשר לנסות שוב בעוד רגע.';
}

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/**
 * The sign-in screen. The demo credentials are public on purpose (shared visitor accounts): "fill" only types them into
 * the form; signing in still goes through the server like any other attempt.
 */
@Component({
  selector: 'app-login-page',
  imports: [FormsModule, Icon],
  template: `
    <main class="login" id="main">
      <section class="login__card" aria-labelledby="login-title">
        <div class="login__brand">
          <span class="wordmark" aria-label="FORMA">
            <span class="wordmark__text">FORMA</span><span class="wordmark__dot" aria-hidden="true"></span>
          </span>
          <h1 class="login__title" id="login-title">כניסה לחנות וליועץ הקניות</h1>
        </div>

        @if (auth.signedOutReason() === 'expired') {
          <p class="notice notice--quiet" role="status"><app-icon name="info" [size]="18" />החיבור הסתיים. יש להתחבר שוב.</p>
        } @else if (auth.signedOutReason() === 'other-tab') {
          <p class="notice notice--quiet" role="status"><app-icon name="info" [size]="18" />בוצעה יציאה מהחשבון בחלון אחר.</p>
        }

        <form class="login__form" novalidate (ngSubmit)="submit()">
          <label class="field">
            <span class="field__label">דוא״ל</span>
            <input
              #emailInput
              class="field__input"
              type="email"
              name="email"
              dir="ltr"
              autocomplete="username"
              inputmode="email"
              spellcheck="false"
              maxlength="254"
              required
              [attr.aria-invalid]="emailError() ? 'true' : null"
              [attr.aria-describedby]="emailError() ? 'email-error' : null"
              [ngModel]="email()"
              (ngModelChange)="email.set($event); emailError.set(null)"
            />
            @if (emailError(); as e) {
              <span class="field__error" id="email-error">{{ e }}</span>
            }
          </label>

          <label class="field">
            <span class="field__label">סיסמה</span>
            <span class="field__wrap">
              <input
                #passwordInput
                class="field__input"
                name="password"
                dir="ltr"
                autocomplete="current-password"
                spellcheck="false"
                maxlength="128"
                required
                [type]="showPassword() ? 'text' : 'password'"
                [attr.aria-invalid]="passwordError() ? 'true' : null"
                [attr.aria-describedby]="passwordError() ? 'password-error' : null"
                [ngModel]="password()"
                (ngModelChange)="password.set($event); passwordError.set(null)"
              />
              <button
                type="button"
                class="icon-button icon-button--sm field__toggle"
                [attr.aria-label]="showPassword() ? 'הסתרת הסיסמה' : 'הצגת הסיסמה'"
                [attr.aria-pressed]="showPassword()"
                (click)="showPassword.set(!showPassword())"
              >
                <app-icon [name]="showPassword() ? 'eye-off' : 'eye'" [size]="18" />
              </button>
            </span>
            @if (passwordError(); as e) {
              <span class="field__error" id="password-error">{{ e }}</span>
            }
          </label>

          @if (error(); as e) {
            <p class="notice notice--error" role="alert" data-login-error><app-icon name="alert" [size]="18" />{{ e }}</p>
          }

          <button type="submit" class="btn btn--primary btn--block" [disabled]="submitting()" [attr.aria-busy]="submitting()">
            {{ submitting() ? 'מתחבר…' : 'כניסה' }}
          </button>
        </form>

        @if (demoAccounts().length) {
          <section class="demo" aria-labelledby="demo-title">
            <h2 class="demo__title" id="demo-title">חשבונות הדגמה</h2>
            <ul class="demo__list">
              @for (account of demoAccounts(); track account.email) {
                <li class="demo__card">
                  <div class="demo__details">
                    <span class="demo__label">{{ account.label }}</span>
                    <span class="demo__line" dir="ltr">{{ account.email }}</span>
                    <span class="demo__line" dir="ltr">{{ account.password }}</span>
                  </div>
                  <button
                    type="button"
                    class="btn btn--secondary btn--sm"
                    [attr.aria-label]="'מילוי הפרטים של ' + account.label"
                    (click)="fill(account)"
                  >
                    מילוי
                  </button>
                </li>
              }
            </ul>
            <p class="demo__note">חשבונות ההדגמה משותפים למבקרים. אין להזין מידע אישי או רגיש.</p>
          </section>
        }
      </section>
    </main>
  `,
  styles: `
    :host {
      display: block;
      min-height: 100dvh;
      background: var(--canvas);
    }
    .login {
      min-height: 100dvh;
      display: grid;
      place-items: center;
      padding: 24px 16px;
    }
    .login__card {
      width: min(100%, 420px);
      background: var(--surface);
      border: 1px solid var(--border);
      border-radius: 16px;
      box-shadow: var(--shadow-2);
      padding: 28px 24px;
      display: grid;
      gap: 20px;
    }
    .login__brand {
      display: grid;
      gap: 10px;
      justify-items: start;
    }
    .login__title {
      margin: 0;
      font-size: 1.25rem;
      font-weight: 600;
    }
    .login__form {
      display: grid;
      gap: 16px;
    }
    .field {
      display: grid;
      gap: 6px;
    }
    .field__label {
      font-weight: 500;
      font-size: 0.95rem;
    }
    .field__wrap {
      position: relative;
      display: block;
    }
    .field__input {
      width: 100%;
      box-sizing: border-box;
      min-height: 46px;
      padding: 10px 14px;
      font: inherit;
      font-size: 1rem;
      color: var(--text);
      background: var(--surface);
      border: 1px solid var(--border-strong);
      border-radius: var(--r-control);
      text-align: left;
    }
    .field__wrap .field__input {
      padding-right: 48px;
    }
    .field__input:focus-visible {
      outline: none;
      box-shadow: var(--focus-ring);
    }
    .field__input[aria-invalid='true'] {
      border-color: var(--error);
    }
    .field__toggle {
      position: absolute;
      inset-block: 0;
      right: 4px;
      margin-block: auto;
    }
    .field__error {
      color: var(--error);
      font-size: 0.875rem;
    }
    .notice {
      margin: 0;
    }
    .demo {
      border-top: 1px solid var(--border);
      padding-top: 18px;
      display: grid;
      gap: 10px;
    }
    .demo__title {
      margin: 0;
      font-size: 1rem;
      font-weight: 600;
    }
    .demo__list {
      list-style: none;
      margin: 0;
      padding: 0;
      display: grid;
      gap: 8px;
    }
    .demo__card {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 12px;
      padding: 10px 12px;
      background: var(--surface-2);
      border-radius: var(--r-control);
    }
    .demo__details {
      display: grid;
      gap: 2px;
      min-width: 0;
    }
    .demo__label {
      font-weight: 500;
    }
    .demo__line {
      color: var(--text-2);
      font-size: 0.875rem;
      overflow-wrap: anywhere;
      text-align: right;
    }
    .demo__note {
      margin: 0;
      color: var(--text-2);
      font-size: 0.875rem;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginPage {
  protected readonly auth = inject(AuthStore);
  private readonly emailInput = viewChild.required<ElementRef<HTMLInputElement>>('emailInput');
  private readonly passwordInput = viewChild.required<ElementRef<HTMLInputElement>>('passwordInput');

  protected readonly email = signal('');
  protected readonly password = signal('');
  protected readonly showPassword = signal(false);
  protected readonly submitting = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly emailError = signal<string | null>(null);
  protected readonly passwordError = signal<string | null>(null);
  protected readonly demoAccounts = signal<DemoAccount[]>([]);

  constructor() {
    // Optional: shown only when the server has the demo accounts switched on.
    inject(AuthApi)
      .demoAccounts()
      .pipe(catchError(() => of([] as DemoAccount[])))
      .subscribe((accounts) => this.demoAccounts.set(accounts));
  }

  protected fill(account: DemoAccount): void {
    this.email.set(account.email);
    this.password.set(account.password);
    this.emailError.set(null);
    this.passwordError.set(null);
    this.error.set(null);
  }

  protected submit(): void {
    if (this.submitting()) return;
    const email = this.email().trim();
    const password = this.password();
    this.error.set(null);
    this.emailError.set(!email ? 'יש להזין כתובת דוא״ל.' : EMAIL.test(email) ? null : 'כתובת הדוא״ל אינה תקינה.');
    this.passwordError.set(password ? null : 'יש להזין סיסמה.');
    if (this.emailError()) return this.emailInput().nativeElement.focus();
    if (this.passwordError()) return this.passwordInput().nativeElement.focus();

    this.submitting.set(true);
    this.auth.login(email, password).subscribe((failure) => {
      this.submitting.set(false);
      if (!failure) return; // the auth state navigates to the store
      this.error.set(loginErrorText(failure));
      this.password.set('');
      this.passwordInput().nativeElement.focus();
    });
  }
}

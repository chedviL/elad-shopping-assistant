import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { AuthStore } from '../core/auth/auth.store';
import { StorefrontShell } from './storefront-shell';

describe('StorefrontShell', () => {
  it('lays out the store (header + main) and the advisor side by side', async () => {
    localStorage.clear();
    await TestBed.configureTestingModule({
      imports: [StorefrontShell],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    TestBed.inject(AuthStore).user.set({ email: 'demo1@forma.example' });
    const fixture = TestBed.createComponent(StorefrontShell);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('main#main router-outlet')).not.toBeNull();
    expect(el.querySelector('app-advisor-panel')).not.toBeNull();
    expect(el.querySelector('.wordmark')).not.toBeNull();
    // The signed-in account and its sign-out button are in the header.
    expect(el.querySelector('.account')?.textContent).toContain('demo1@forma.example');
    expect(el.querySelector('.account button')?.textContent).toContain('יציאה');
    // Categories come from the server; nothing else is requested on start without a stored conversation.
    TestBed.inject(HttpTestingController).expectOne('/api/catalog/categories').flush({ roots: [] });
    TestBed.inject(HttpTestingController).verify();
  });
});

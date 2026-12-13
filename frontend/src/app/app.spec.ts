import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { App } from './app';

describe('App', () => {
  it('lays out the store (header + main) and the advisor side by side', async () => {
    localStorage.clear();
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('main#main router-outlet')).not.toBeNull();
    expect(el.querySelector('app-advisor-panel')).not.toBeNull();
    expect(el.querySelector('.wordmark')).not.toBeNull();
    // Categories come from the server; nothing else is requested on start without a stored conversation.
    TestBed.inject(HttpTestingController).expectOne('/api/catalog/categories').flush({ roots: [] });
    TestBed.inject(HttpTestingController).verify();
  });
});

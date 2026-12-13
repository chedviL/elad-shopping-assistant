import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { ConversationStore } from '../advisor/conversation.store';
import { LayoutService } from '../core/layout/layout.service';
import { shoeDetails } from '../testing/fixtures';
import { ProductPage } from './product-page';

describe('ProductPage', () => {
  let fixture: ComponentFixture<ProductPage>;
  let http: HttpTestingController;

  async function open(query: { variant?: string; from?: string } = {}) {
    TestBed.configureTestingModule({
      imports: [ProductPage],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ProductPage);
    fixture.componentRef.setInput('slug', 'city-running-shoe');
    if (query.variant) fixture.componentRef.setInput('variant', query.variant);
    if (query.from) fixture.componentRef.setInput('from', query.from);
    fixture.detectChanges();
    http.expectOne('/api/catalog/products/city-running-shoe').flush(shoeDetails());
    fixture.detectChanges();
    await fixture.whenStable();
  }

  const el = () => fixture.nativeElement as HTMLElement;
  const price = () => el().querySelector('.pdp__price-row .price__now')?.textContent?.trim();
  const mainImage = () => el().querySelector<HTMLImageElement>('.pdp__main-image img')?.getAttribute('src');
  const sizeButton = (label: string) =>
    [...el().querySelectorAll<HTMLButtonElement>('.size-option')].find((b) => b.textContent?.trim() === label)!;
  const colorButton = (name: string) => el().querySelector<HTMLButtonElement>(`.color-option[title="${name}"]`)!;

  afterEach(() => http.verify());

  it('shows the default SKU: its price, its sale price and its own color photo', async () => {
    await open();
    expect(price()).toBe('199 ₪');
    expect(el().querySelector('.price__was')?.textContent?.trim()).toBe('299 ₪');
    expect(mainImage()).toBe('https://img.test/white.webp');
    expect(el().querySelector('.stock')?.textContent).toContain('במלאי');
  });

  it('pre-selects the recommended SKU and says it was the recommended one', async () => {
    await open({ variant: '32', from: 'rec' });
    expect(price()).toBe('349 ₪');
    expect(colorButton('שחור').getAttribute('aria-pressed')).toBe('true');
    expect(sizeButton('40').getAttribute('aria-pressed')).toBe('true');
    expect(el().querySelector('.pdp__rec-note')).not.toBeNull();
  });

  it('changing the color keeps price, availability and photo on one existing SKU; a missing combination cannot be chosen', async () => {
    await open();
    colorButton('שחור').click();
    fixture.detectChanges();
    // white/38 → black/38 exists (sold out): kept, and said so.
    expect(sizeButton('38').getAttribute('aria-pressed')).toBe('true');
    expect(price()).toBe('349 ₪');
    expect(el().querySelector('.stock')?.textContent).toContain('אזל מהמלאי');
    // black has no photo of its own: the general photo, never the white one.
    expect(mainImage()).toBe('https://img.test/main.webp');

    colorButton('לבן').click();
    fixture.detectChanges();
    expect(sizeButton('40').disabled).toBe(true); // white/40 does not exist
    expect(sizeButton('40').getAttribute('aria-label')).toContain('לא קיימת');
  });

  it('"ask the advisor" puts the chosen SKU into the composer as context and opens the advisor', async () => {
    await open({ variant: '32' });
    const layout = TestBed.inject(LayoutService);
    const store = TestBed.inject(ConversationStore);
    el().querySelector<HTMLButtonElement>('.pdp__ask .btn')!.click();
    expect(store.productContext()).toMatchObject({ slug: 'city-running-shoe', colorName: 'שחור', sizeLabel: '40', variantId: '32' });
    expect(layout.composerFocus()).toBeGreaterThan(0);
  });

  it('a product that is no longer in the store says so instead of failing', async () => {
    TestBed.configureTestingModule({
      imports: [ProductPage],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ProductPage);
    fixture.componentRef.setInput('slug', 'gone');
    fixture.detectChanges();
    http.expectOne('/api/catalog/products/gone').flush({ code: 'product_not_found' }, { status: 404, statusText: 'Not Found' });
    fixture.detectChanges();
    expect(el().textContent).toContain('כבר לא זמין');
  });
});

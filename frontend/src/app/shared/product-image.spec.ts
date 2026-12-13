import { ComponentFixture, TestBed } from '@angular/core/testing';

import { ProductImage } from './product-image';

describe('ProductImage', () => {
  let fixture: ComponentFixture<ProductImage>;

  beforeEach(() => {
    fixture = TestBed.createComponent(ProductImage);
  });

  const el = () => fixture.nativeElement as HTMLElement;

  it('without a URL shows a placeholder tinted with the SKU color, never another image', () => {
    fixture.componentRef.setInput('image', { url: null, altText: 'נעל לבנה' });
    fixture.componentRef.setInput('hex', '#FFFFFF');
    fixture.detectChanges();
    expect(el().querySelector('img')).toBeNull();
    expect(el().querySelector('[role="img"]')?.getAttribute('aria-label')).toBe('נעל לבנה');
  });

  it('a URL that fails to load (expired) is reported once and replaced by the placeholder', () => {
    const expired = vi.fn();
    fixture.componentInstance.expired.subscribe(expired);
    fixture.componentRef.setInput('image', { url: 'https://img.test/a.webp', altText: 'תיק' });
    fixture.detectChanges();
    const img = el().querySelector('img')!;
    expect(img.getAttribute('loading')).toBe('lazy');
    expect(img.getAttribute('width')).toBe('1200'); // space reserved before loading
    img.dispatchEvent(new Event('error'));
    fixture.detectChanges();
    expect(expired).toHaveBeenCalledTimes(1);
    expect(el().querySelector('img')).toBeNull();

    // A fresh URL gets a new chance.
    fixture.componentRef.setInput('image', { url: 'https://img.test/a.webp?fresh', altText: 'תיק' });
    fixture.detectChanges();
    expect(el().querySelector('img')).not.toBeNull();
  });
});

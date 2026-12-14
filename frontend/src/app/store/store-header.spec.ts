import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { CategoryNode } from '../core/api/catalog.models';
import { LayoutService } from '../core/layout/layout.service';
import { StoreHeader } from './store-header';

const node = (slug: string, nameHe: string, children: CategoryNode[] = []): CategoryNode => ({
  slug,
  nameHe,
  productCount: 10,
  children,
});

describe('StoreHeader menus', () => {
  let fixture: ComponentFixture<StoreHeader>;

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({
      imports: [StoreHeader],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(StoreHeader);
    fixture.detectChanges();
    TestBed.inject(HttpTestingController)
      .expectOne('/api/catalog/categories')
      .flush({
        roots: [
          node('clothing', 'ביגוד', [node('tops', 'חולצות'), node('dresses', 'שמלות')]),
          node('bags', 'תיקים', [node('backpacks', 'תיקי גב')]),
        ],
      });
    fixture.detectChanges();
  });

  afterEach(() => {
    fixture.destroy();
    vi.useRealTimers();
  });

  const el = () => fixture.nativeElement as HTMLElement;
  const items = () => [...el().querySelectorAll<HTMLElement>('.main-nav__item')];
  const menu = () => el().querySelector('.nav-menu');
  const pointer = (
    target: Element,
    type: 'pointerenter' | 'pointerleave',
    pointerType = 'mouse',
  ) => {
    const event = new MouseEvent(type, { bubbles: false });
    Object.defineProperty(event, 'pointerType', { value: pointerType });
    target.dispatchEvent(event);
    fixture.detectChanges();
  };
  const wait = (ms: number) => {
    vi.advanceTimersByTime(ms);
    fixture.detectChanges();
  };

  it('a quick pass over a department opens nothing; resting on it opens its menu', () => {
    pointer(items()[0], 'pointerenter');
    wait(80);
    pointer(items()[0], 'pointerleave');
    wait(400);
    expect(menu()).toBeNull();

    pointer(items()[0], 'pointerenter');
    wait(200);
    expect(menu()?.textContent).toContain('שמלות');
    expect(items()[0].querySelector('.main-nav__toggle')?.getAttribute('aria-expanded')).toBe(
      'true',
    );
  });

  it('leaving the department and its menu closes it after a short grace; coming back in time keeps it', () => {
    pointer(items()[0], 'pointerenter');
    wait(200);
    pointer(items()[0], 'pointerleave');
    wait(100);
    pointer(items()[0], 'pointerenter');
    wait(400);
    expect(menu()).not.toBeNull();
    pointer(items()[0], 'pointerleave');
    wait(300);
    expect(menu()).toBeNull();
  });

  it('touch does not open on hover: the button opens and closes the menu', () => {
    pointer(items()[0], 'pointerenter', 'touch');
    wait(400);
    expect(menu()).toBeNull();
    const toggle = items()[0].querySelector<HTMLButtonElement>('.main-nav__toggle')!;
    toggle.click();
    fixture.detectChanges();
    expect(menu()).not.toBeNull();
    toggle.click();
    fixture.detectChanges();
    expect(menu()).toBeNull();
  });

  it('Escape closes the menu and gives focus back to its button; a click outside closes it too', () => {
    const toggle = items()[1].querySelector<HTMLButtonElement>('.main-nav__toggle')!;
    toggle.click();
    fixture.detectChanges();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    fixture.detectChanges();
    expect(menu()).toBeNull();
    expect(document.activeElement).toBe(toggle);

    toggle.click();
    fixture.detectChanges();
    document.body.dispatchEvent(new MouseEvent('pointerdown', { bubbles: true }));
    fixture.detectChanges();
    expect(menu()).toBeNull();
  });

  it('on a compact screen, Escape closes the departments menu and focus goes back to its button', () => {
    TestBed.inject(LayoutService).compact.set(true);
    fixture.detectChanges();
    const button = el().querySelector<HTMLButtonElement>('[aria-controls="mobile-menu"]')!;
    button.click();
    fixture.detectChanges();
    expect(el().querySelector('#mobile-menu')?.textContent).toContain('תיקים');
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    fixture.detectChanges();
    expect(el().querySelector('#mobile-menu')).toBeNull();
    expect(document.activeElement).toBe(button);
  });

  it('with a menu open, moving to the next department follows at once', () => {
    pointer(items()[0], 'pointerenter');
    wait(200);
    pointer(items()[0], 'pointerleave');
    pointer(items()[1], 'pointerenter');
    expect(menu()?.textContent).toContain('תיקי גב');
  });
});

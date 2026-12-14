import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { appConfig } from '../app.config';
import { CategoryNode } from '../core/api/catalog.models';
import { SESSION_SCOPED } from '../core/auth/session-reset';
import { CategoryCovers, featured } from './category-covers';

const node = (slug: string, productCount: number, children: CategoryNode[] = []): CategoryNode => ({
  slug,
  nameHe: slug,
  productCount,
  children,
});

describe('featured categories', () => {
  it('takes second-level categories in turns across departments, skipping thin ones', () => {
    const roots = [
      node('clothing', 30, [node('tops', 20), node('dresses', 9), node('sleepwear', 4)]),
      node('footwear', 20, [node('sneakers', 15), node('slippers', 2)]),
      node('bags', 10, [node('backpacks', 8)]),
    ];
    expect(featured(roots).map((f) => `${f.root.slug}/${f.node.slug}`)).toEqual([
      'clothing/tops',
      'footwear/sneakers',
      'bags/backpacks',
      'clothing/dresses',
      'clothing/sleepwear',
    ]);
  });
});

describe('category covers across users', () => {
  const roots = [node('footwear', 20, [node('sneakers', 15), node('boots', 5)])];
  const page = (slug: string) => ({
    items: [{ slug, variant: { image: { url: `https://signed/${slug}` } } }],
    page: 1,
    pageSize: 1,
    total: 1,
  });

  it('is reset with the session (registered in the app) and loads again after a new sign-in', () => {
    TestBed.configureTestingModule({ providers: [...appConfig.providers, provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const covers = TestBed.inject(CategoryCovers);
    const scoped = TestBed.inject(SESSION_SCOPED);
    expect(scoped).toContain(covers);

    covers.load(roots);
    for (const req of http.match((r) => r.url.includes('/api/catalog/products'))) {
      req.flush(page(req.request.params.get('category') ?? ''));
    }
    expect(covers.covers().every((c) => c.status === 'ready' && c.product)).toBe(true);

    // A request still in flight when the user changes must not land in the next user's covers.
    covers.imageExpired();
    const late = http.match((r) => r.url.includes('/api/catalog/products'));
    for (const s of scoped) s.resetForUser(null);
    expect(covers.covers()).toEqual([]);
    for (const req of late) req.flush(page('stale'));
    expect(covers.covers()).toEqual([]);

    covers.load(roots);
    const again = http.match((r) => r.url.includes('/api/catalog/products'));
    expect(again.length).toBe(2);
    for (const req of again) req.flush(page(req.request.params.get('category') ?? ''));
    expect(covers.covers().map((c) => c.product?.slug)).toEqual(['sneakers', 'boots']);
  });
});

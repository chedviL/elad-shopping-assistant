import { Injectable, computed, inject, signal } from '@angular/core';

import { CatalogApi } from '../core/api/catalog-api';
import { CategoryNode, ProductSummary } from '../core/api/catalog.models';
import { SessionScoped } from '../core/auth/session-reset';

/** A category to show as a picture: its real first product (catalog order) and that SKU's own color photo. */
export interface CategoryCover {
  node: CategoryNode;
  root: CategoryNode;
  product: ProductSummary | null;
  status: 'loading' | 'ready' | 'error';
}

/** Below this many products a category is too thin to feature on the front page. */
const MIN_PRODUCTS = 3;
const MAX_CATEGORIES = 14;

/**
 * Picks the categories the front page features (second level of every department, interleaved so neighbours differ)
 * and fetches one product per category for its photo: one small request each, once per visit, shared by the hero and
 * the category rail. Nothing is invented: names and counts are the server's, the photo is a real product's.
 */
@Injectable({ providedIn: 'root' })
export class CategoryCovers implements SessionScoped {
  private readonly api = inject(CatalogApi);
  private readonly products = signal<
    Record<string, { product: ProductSummary | null; status: CategoryCover['status'] }>
  >({});
  private readonly roots = signal<CategoryNode[]>([]);
  /** Images expire (signed URLs): a failed photo may ask for fresh data once. */
  private refreshed = false;
  /** Bumped on every reset, so a reply that was in flight for the previous user is dropped. */
  private generation = 0;

  readonly covers = computed<CategoryCover[]>(() => {
    const loaded = this.products();
    return featured(this.roots()).map(({ node, root }) => ({
      node,
      root,
      product: loaded[node.slug]?.product ?? null,
      status: loaded[node.slug]?.status ?? 'loading',
    }));
  });

  /** One cover per department, for the opening (different kinds of products side by side). */
  readonly perDepartment = computed(() => {
    const seen = new Set<string>();
    return this.covers().filter((c) => {
      if (seen.has(c.root.slug) || !c.product?.variant.image) return false;
      seen.add(c.root.slug);
      return true;
    });
  });

  load(roots: CategoryNode[]): void {
    if (!roots.length || this.roots().length) return;
    this.roots.set(roots);
    for (const { node } of featured(roots)) this.fetch(node.slug);
  }

  imageExpired(): void {
    if (this.refreshed) return;
    this.refreshed = true;
    for (const { node } of featured(this.roots())) this.fetch(node.slug);
  }

  /** A new user (or none): drop every cover and its signed image URL; the next load asks the server again. */
  resetForUser(): void {
    this.generation++;
    this.products.set({});
    this.roots.set([]);
    this.refreshed = false;
  }

  private fetch(slug: string): void {
    const generation = this.generation;
    this.products.update((map) => ({
      ...map,
      [slug]: {
        product: map[slug]?.product ?? null,
        status: map[slug]?.product ? 'ready' : 'loading',
      },
    }));
    this.api.products({ category: slug, page: 1, pageSize: 1 }).subscribe({
      next: (page) =>
        generation === this.generation &&
        this.products.update((map) => ({
          ...map,
          [slug]: { product: page.items[0] ?? null, status: 'ready' },
        })),
      error: () =>
        generation === this.generation &&
        this.products.update((map) => ({
          ...map,
          [slug]: { product: map[slug]?.product ?? null, status: 'error' },
        })),
    });
  }
}

/** Second-level categories of every department, taken in turns (one from each department, then the next round). */
export function featured(roots: CategoryNode[]): { node: CategoryNode; root: CategoryNode }[] {
  const queues = roots.map((root) =>
    root.children.filter((c) => c.productCount >= MIN_PRODUCTS).map((node) => ({ node, root })),
  );
  const out: { node: CategoryNode; root: CategoryNode }[] = [];
  for (
    let round = 0;
    out.length < MAX_CATEGORIES && queues.some((q) => q.length > round);
    round++
  ) {
    for (const q of queues) if (q[round] && out.length < MAX_CATEGORIES) out.push(q[round]);
  }
  return out;
}

import { Injectable, computed, inject, signal } from '@angular/core';

import { CatalogApi } from '../core/api/catalog-api';
import { CategoryNode } from '../core/api/catalog.models';
import { SessionScoped } from '../core/auth/session-reset';

export interface CategoryEntry {
  node: CategoryNode;
  parent: CategoryNode | null;
  root: CategoryNode;
}

/** The category tree from the server (loaded once), with lookups by slug. Navigation never involves the AI. */
@Injectable({ providedIn: 'root' })
export class CategoryStore implements SessionScoped {
  private readonly api = inject(CatalogApi);

  readonly roots = signal<CategoryNode[]>([]);
  readonly status = signal<'idle' | 'loading' | 'ready' | 'error'>('idle');

  readonly bySlug = computed(() => {
    const map = new Map<string, CategoryEntry>();
    const walk = (node: CategoryNode, parent: CategoryNode | null, root: CategoryNode) => {
      map.set(node.slug, { node, parent, root });
      node.children.forEach((child) => walk(child, node, root));
    };
    this.roots().forEach((root) => walk(root, null, root));
    return map;
  });

  load(): void {
    if (this.status() === 'loading' || this.status() === 'ready') return;
    this.status.set('loading');
    this.api.categories().subscribe({
      next: (tree) => {
        this.roots.set(tree.roots);
        this.status.set('ready');
      },
      error: () => {
        this.api.resetCategories();
        this.status.set('error');
      },
    });
  }

  /** A new session: a load that failed (for example 401 before sign-in) is tried again; the tree itself is not personal. */
  resetForUser(): void {
    if (this.status() === 'error') this.status.set('idle');
  }

  find(slug: string | null | undefined): CategoryEntry | null {
    return slug ? (this.bySlug().get(slug) ?? null) : null;
  }
}

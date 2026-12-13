import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Subscription } from 'rxjs';

import { CatalogApi } from '../core/api/catalog-api';
import { ProductSummary } from '../core/api/catalog.models';
import { ProductCardComponent, fromSummary } from './product-card';

/**
 * A paged product list from the server (catalog order), with "load more". Loading shows skeleton cards, a failure
 * offers a retry, and a failed image (expired signed URL) re-reads the loaded pages once.
 */
@Component({
  selector: 'app-catalog-grid',
  imports: [ProductCardComponent],
  template: `
    @if (status() === 'error' && items().length === 0) {
      <div class="state-block" role="alert">
        <p class="state-block__title">לא הצלחנו לטעון את המוצרים</p>
        <p class="state-block__text">ייתכן שיש תקלה זמנית בחיבור.</p>
        <button type="button" class="btn btn--secondary" (click)="reload()">ניסיון נוסף</button>
      </div>
    } @else if (status() === 'ready' && items().length === 0) {
      <div class="state-block">
        <p class="state-block__title">אין כרגע מוצרים להצגה כאן</p>
      </div>
    } @else {
      <div class="product-grid" [class.product-grid--compact]="compact()" [attr.aria-busy]="status() === 'loading'">
        @for (product of visible(); track product.productId; let i = $index) {
          <app-product-card
            class="enter-fade"
            [style.--i]="i % pageSize()"
            [card]="toView(product)"
            [priority]="i < priorityCount()"
            [showDescription]="!compact()"
            (imageExpired)="imageExpired()"
          />
        }
        @if (status() === 'loading') {
          @for (s of skeletons(); track $index) {
            <div class="pcard pcard--skeleton" aria-hidden="true">
              <div class="skeleton skeleton--media"></div>
              <div class="skeleton skeleton--line"></div>
              <div class="skeleton skeleton--line skeleton--short"></div>
            </div>
          }
        }
      </div>
      @if (paged() && items().length > 0) {
        <div class="grid-footer">
          <p class="grid-footer__count" aria-live="polite">מוצגים {{ items().length }} מתוך {{ total() }} פריטים</p>
          @if (items().length < total()) {
            <button type="button" class="btn btn--secondary" [disabled]="status() === 'loading'" (click)="more()">
              {{ status() === 'error' ? 'ניסיון נוסף' : 'עוד פריטים' }}
            </button>
          }
        </div>
      }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CatalogGrid {
  private readonly api = inject(CatalogApi);

  /** Category slug; null = the whole catalog. */
  readonly category = input<string | null>(null);
  readonly pageSize = input(24);
  /** false = one page only (a preview rail). */
  readonly paged = input(true);
  readonly compact = input(false);
  readonly priorityCount = input(4);
  /** Products to leave out (e.g. the ones already shown as recommendations). */
  readonly exclude = input<readonly string[]>([]);

  protected readonly items = signal<ProductSummary[]>([]);
  protected readonly total = signal(0);
  protected readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  private page = 0;
  private request: Subscription | null = null;
  private refreshedImages = false;

  protected readonly visible = computed(() => {
    const exclude = new Set(this.exclude());
    return this.items().filter((p) => !exclude.has(p.productId));
  });
  protected readonly skeletons = computed(() => Array.from({ length: this.items().length ? 4 : Math.min(this.pageSize(), 8) }));

  constructor() {
    effect(() => {
      this.category();
      this.pageSize();
      untracked(() => this.reload());
    });
  }

  protected toView = fromSummary;

  reload(): void {
    this.items.set([]);
    this.total.set(0);
    this.page = 0;
    this.refreshedImages = false;
    this.more();
  }

  protected more(): void {
    this.request?.unsubscribe();
    this.status.set('loading');
    const next = this.page + 1;
    this.request = this.api.products({ category: this.category(), page: next, pageSize: this.pageSize() }).subscribe({
      next: (page) => {
        this.page = next;
        this.items.update((list) => [...list, ...page.items.filter((p) => !list.some((q) => q.productId === p.productId))]);
        this.total.set(page.totalCount);
        this.status.set('ready');
      },
      error: () => this.status.set('error'),
    });
  }

  /** Signed URLs expire: re-read what is loaded, once, so the images come back without a reload loop. */
  protected imageExpired(): void {
    if (this.refreshedImages || this.status() === 'loading') return;
    this.refreshedImages = true;
    const pages = this.page;
    const size = this.pageSize();
    this.request?.unsubscribe();
    this.request = this.api.products({ category: this.category(), page: 1, pageSize: Math.min(pages * size, 48) }).subscribe({
      next: (page) => {
        const fresh = new Map(page.items.map((p) => [p.productId, p]));
        this.items.update((list) => list.map((p) => fresh.get(p.productId) ?? p));
      },
    });
  }
}

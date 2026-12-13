import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

import { ConversationStore } from '../advisor/conversation.store';
import { CatalogApi } from '../core/api/catalog-api';
import { ProductSummary } from '../core/api/catalog.models';
import { LayoutService } from '../core/layout/layout.service';
import { Icon } from '../shared/icon';
import { ProductImage } from '../shared/product-image';
import { CatalogGrid } from './catalog-grid';
import { CategoryStore } from './category.store';
import { Recommendations } from './recommendations';

/**
 * The store's front page: the advisor's recommendations first when there are any (otherwise a compact editorial opening
 * built from real catalog photos), more from the recommended category, and a short preview of every main category.
 */
@Component({
  selector: 'app-home-page',
  imports: [RouterLink, Icon, ProductImage, CatalogGrid, Recommendations],
  template: `
    <!-- With an active list the recommendations lead the page; the opening returns when the conversation starts over. -->
    @if (!hasList()) {
      <section class="hero" aria-labelledby="hero-title">
        <div class="hero__copy enter-rise">
          <p class="eyebrow">אופנה, הנעלה, תיקים ואביזרים</p>
          <h1 id="hero-title" class="hero__title">מוצאים את מה שמתאים.<br />בלי לחפש לבד.</h1>
          <p class="hero__lead">
            גלשו בקטלוג בקצב שלכם, או ספרו ליועץ מה אתם מחפשים: מידה, תקציב, אירוע או סתם תחושה. כל המלצה מגיעה מהפריטים
            שבחנות.
          </p>
          <div class="hero__actions">
            <button type="button" class="btn btn--primary" (click)="layout.openAdvisor()">
              <app-icon name="chat" [size]="18" />
              לשאול את היועץ
            </button>
            <a class="btn btn--secondary" routerLink="/catalog">לכל הקטלוג</a>
          </div>
          @if (totalCount()) {
            <p class="hero__meta">{{ totalCount() }} פריטים · {{ categories.roots().length }} מחלקות</p>
          }
        </div>
        <div class="hero__collage" aria-hidden="true">
          @for (p of heroProducts(); track p.productId; let i = $index) {
            <a class="hero__tile hero__tile--{{ i }}" [routerLink]="['/p', p.slug]" tabindex="-1">
              <app-product-image
                [image]="p.variant.image"
                [hex]="hexOf(p)"
                [caption]="p.category.nameHe"
                [fallbackAlt]="p.nameHe"
                [priority]="true"
              />
            </a>
          } @empty {
            @for (s of [0, 1, 2]; track s) {
              <div class="hero__tile hero__tile--{{ s }} skeleton"></div>
            }
          }
        </div>
      </section>
    }

    <app-recommendations />

    @if (moreFrom(); as more) {
      <section class="shelf" aria-labelledby="more-title">
        <header class="shelf__head">
          <h2 id="more-title" class="shelf__title">עוד מקטגוריית {{ more.nameHe }}</h2>
          <a class="shelf__link" [routerLink]="['/c', more.slug]">
            לכל הקטגוריה
            <app-icon name="arrow-left" [size]="16" />
          </a>
        </header>
        <app-catalog-grid [category]="more.slug" [pageSize]="8" [paged]="false" [compact]="true" [exclude]="recommendedIds()" />
      </section>
    }

    <nav class="dept-strip" aria-label="מחלקות">
      @for (root of categories.roots(); track root.slug) {
        <a class="dept" [routerLink]="['/c', root.slug]">
          <span class="dept__name">{{ root.nameHe }}</span>
          <span class="dept__count">{{ root.productCount }} פריטים</span>
          <app-icon name="arrow-left" [size]="18" class="dept__arrow" />
        </a>
      } @empty {
        @for (s of [0, 1, 2, 3, 4]; track s) {
          <div class="dept dept--skeleton skeleton" aria-hidden="true"></div>
        }
      }
    </nav>

    @for (root of categories.roots(); track root.slug) {
      <section class="shelf" [attr.aria-labelledby]="'shelf-' + root.slug">
        <header class="shelf__head">
          <h2 [id]="'shelf-' + root.slug" class="shelf__title">{{ root.nameHe }}</h2>
          <a class="shelf__link" [routerLink]="['/c', root.slug]">
            לכל ה{{ root.nameHe }}
            <app-icon name="arrow-left" [size]="16" />
          </a>
        </header>
        <app-catalog-grid [category]="root.slug" [pageSize]="4" [paged]="false" [compact]="true" [priorityCount]="0" />
      </section>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HomePage {
  private readonly api = inject(CatalogApi);
  protected readonly layout = inject(LayoutService);
  protected readonly categories = inject(CategoryStore);
  private readonly conversation = inject(ConversationStore);

  private readonly opening = signal<ProductSummary[]>([]);
  protected readonly totalCount = signal<number | null>(null);

  /** Three products from different departments, preferring ones with a photo. */
  protected readonly heroProducts = computed(() => {
    const items = this.opening();
    const withPhoto = items.filter((p) => p.variant.image?.url);
    const pool = withPhoto.length >= 3 ? withPhoto : items;
    const picked: ProductSummary[] = [];
    for (const p of pool) {
      if (picked.length === 3) break;
      if (!picked.some((q) => q.category.slug === p.category.slug)) picked.push(p);
    }
    return picked.length === 3 ? picked : pool.slice(0, 3);
  });

  /** When every recommended product shares one category (server data), offer the rest of that category. */
  protected readonly moreFrom = computed(() => {
    const list = this.conversation.activeList();
    if (!list) return null;
    const slugs = new Set(list.products.map((p) => p.category));
    if (slugs.size !== 1) return null;
    const slug = [...slugs][0];
    return this.categories.find(slug)?.node ?? null;
  });
  protected readonly hasList = computed(() => !!this.conversation.activeList());
  protected readonly recommendedIds = computed(() => this.conversation.activeList()?.products.map((p) => p.productId) ?? []);

  constructor() {
    this.categories.load();
    this.api.products({ page: 1, pageSize: 48 }).subscribe({
      next: (page) => {
        this.totalCount.set(page.totalCount);
        // Spread the picks across the catalog (it is ordered by department).
        const step = Math.max(Math.floor(page.items.length / 9), 1);
        this.opening.set(page.items.filter((_, i) => i % step === 0));
      },
      error: () => this.opening.set([]),
    });
  }

  protected hexOf(p: ProductSummary): string | null {
    return p.colors.find((c) => c.code === p.variant.colorCode)?.hex ?? null;
  }
}

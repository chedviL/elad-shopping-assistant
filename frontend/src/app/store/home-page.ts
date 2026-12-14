import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';

import { SUGGESTIONS } from '../advisor/suggestions';
import { ConversationStore } from '../advisor/conversation.store';
import { LayoutService } from '../core/layout/layout.service';
import { Icon } from '../shared/icon';
import { ProductImage } from '../shared/product-image';
import { CatalogGrid } from './catalog-grid';
import { CategoryCovers } from './category-covers';
import { CategoryRail } from './category-rail';
import { CategoryStore } from './category.store';
import { Recommendations } from './recommendations';

/**
 * The store's front page: the advisor's recommendations first when there are any (otherwise an editorial opening built
 * from real photos of different departments, with real example requests for the advisor), then the category carousel,
 * more from the recommended category, and a short preview of every main department.
 */
@Component({
  selector: 'app-home-page',
  imports: [RouterLink, Icon, ProductImage, CatalogGrid, Recommendations, CategoryRail],
  template: `
    <!-- With an active list the recommendations lead the page; the opening returns when the conversation starts over. -->
    @if (!hasList()) {
      <section class="hero" aria-labelledby="hero-title">
        <div class="hero__copy">
          <p class="eyebrow hero__eyebrow">
            <span class="hero__eyebrow-mark" aria-hidden="true"></span>אופנה, הנעלה, תיקים ואביזרים
          </p>
          <h1 id="hero-title" class="hero__title">
            מוצאים את מה שמתאים.<br /><span class="hero__title-soft">בלי לחפש לבד.</span>
          </h1>
          <p class="hero__lead">
            גלשו בקטלוג בקצב שלכם, או ספרו ליועץ הקניות מה אתם מחפשים. הוא מבין מידה, תקציב, אירוע
            וגם סתם תחושה, וממליץ רק מתוך הפריטים שבחנות, עם הסבר למה כל אחד מתאים.
          </p>
          <div class="hero__actions">
            <button type="button" class="btn btn--primary btn--lg" (click)="layout.openAdvisor()">
              <app-icon name="chat" [size]="18" />
              לשאול את היועץ
            </button>
            <a class="btn btn--secondary btn--lg" routerLink="/catalog">לכל הקטלוג</a>
          </div>
          <div class="hero__try">
            <p class="hero__try-label" id="hero-try">אפשר לבקש, למשל:</p>
            <ul class="hero__try-list" aria-labelledby="hero-try">
              @for (s of examples; track s.text) {
                <li>
                  <button type="button" class="try-chip" (click)="tryExample(s.text)">
                    <app-icon [name]="s.icon" [size]="14" />
                    {{ s.text }}
                  </button>
                </li>
              }
            </ul>
          </div>
        </div>
        <div class="hero__mosaic">
          @for (c of heroCovers(); track c.node.slug; let i = $index) {
            <a class="hero__tile" [style.--i]="i" [routerLink]="['/c', c.node.slug]">
              <app-product-image
                [image]="c.product!.variant.image"
                [fallbackAlt]="c.product!.nameHe"
                [priority]="true"
                (expired)="covers.imageExpired()"
              />
              <span class="hero__tile-label">
                {{ c.node.nameHe }}
                <app-icon name="arrow-left" [size]="14" />
              </span>
            </a>
          } @empty {
            @for (s of [0, 1, 2, 3]; track s) {
              <div class="hero__tile skeleton" aria-hidden="true"></div>
            }
          }
        </div>
      </section>
    }

    <app-recommendations />

    @if (moreFrom(); as more) {
      <section class="shelf" aria-labelledby="more-title">
        <header class="shelf__head">
          <h2 id="more-title" class="section-title">עוד מקטגוריית {{ more.nameHe }}</h2>
          <a class="shelf__link" [routerLink]="['/c', more.slug]">
            לכל הקטגוריה
            <app-icon name="arrow-left" [size]="16" />
          </a>
        </header>
        <app-catalog-grid
          [category]="more.slug"
          [pageSize]="8"
          [paged]="false"
          [compact]="true"
          [exclude]="recommendedIds()"
        />
      </section>
    }

    @if (categories.roots().length) {
      <app-category-rail />
    } @else {
      <div class="rail-skeleton" aria-hidden="true">
        @for (s of [0, 1, 2, 3, 4]; track s) {
          <div class="skeleton"></div>
        }
      </div>
    }

    @for (root of departments(); track root.slug) {
      <section class="shelf" [attr.aria-labelledby]="'shelf-' + root.slug">
        <header class="shelf__head">
          <div>
            <h2 [id]="'shelf-' + root.slug" class="section-title">{{ root.nameHe }}</h2>
            <p class="shelf__meta">{{ root.productCount }} פריטים</p>
          </div>
          <a class="shelf__link" [routerLink]="['/c', root.slug]">
            לכל ה{{ root.nameHe }}
            <app-icon name="arrow-left" [size]="16" />
          </a>
        </header>
        <app-catalog-grid
          [category]="root.slug"
          [pageSize]="4"
          [paged]="false"
          [compact]="true"
          [priorityCount]="0"
        />
      </section>
    }
  `,
  host: { class: 'page-enter' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HomePage {
  protected readonly layout = inject(LayoutService);
  protected readonly categories = inject(CategoryStore);
  protected readonly covers = inject(CategoryCovers);
  private readonly conversation = inject(ConversationStore);

  /** Three of the advisor's real example requests: one exact, one by need, one by occasion. */
  protected readonly examples = [SUGGESTIONS[0], SUGGESTIONS[2], SUGGESTIONS[3]];

  /** One photo per department (a garment, a shoe, a bag, an accessory), from the same data as the carousel. */
  protected readonly heroCovers = computed(() => this.covers.perDepartment().slice(0, 4));

  /** Departments with their own shelf (collections regroup the same products, so they live in the carousel only). */
  protected readonly departments = computed(() =>
    this.categories.roots().filter((r) => r.slug !== 'collections'),
  );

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
  protected readonly recommendedIds = computed(
    () => this.conversation.activeList()?.products.map((p) => p.productId) ?? [],
  );

  constructor() {
    this.categories.load();
    effect(() => {
      const roots = this.categories.roots();
      untracked(() => this.covers.load(roots));
    });
  }

  /** An example goes into the advisor's box (not sent): the customer sees it, can change it, and sends it. */
  protected tryExample(text: string): void {
    if (!this.conversation.busy()) this.conversation.draft.set(text);
    this.layout.openAdvisor();
  }
}

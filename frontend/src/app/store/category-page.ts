import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';

import { CategoryNode } from '../core/api/catalog.models';
import { Icon } from '../shared/icon';
import { CatalogGrid } from './catalog-grid';
import { CategoryStore } from './category.store';
import { Recommendations } from './recommendations';

/** A category (with its subcategories) or, without a slug, the whole catalog. Recommendations stay on top. */
@Component({
  selector: 'app-category-page',
  imports: [RouterLink, RouterLinkActive, Icon, CatalogGrid, Recommendations],
  template: `
    <app-recommendations />

    <header class="page-head enter-rise">
      <nav class="breadcrumb" aria-label="מיקום בחנות">
        <a routerLink="/">החנות</a>
        @if (entry()?.parent; as parent) {
          <app-icon name="chevron-left" [size]="14" />
          <a [routerLink]="['/c', parent.slug]">{{ parent.nameHe }}</a>
        }
      </nav>
      <h1 class="page-head__title">{{ title() }}</h1>
      @if (count() !== null) {
        <p class="page-head__meta">{{ count() }} פריטים</p>
      }
      @if (chips().length) {
        <nav class="chips" aria-label="תת־קטגוריות">
          @if (chipsParent(); as parent) {
            <a
              class="chip"
              [routerLink]="['/c', parent.slug]"
              [class.is-active]="parent.slug === slug()"
              >הכול</a
            >
          }
          @for (child of chips(); track child.slug) {
            <a class="chip" [routerLink]="['/c', child.slug]" routerLinkActive="is-active">
              {{ child.nameHe }}
              <span class="chip__count">{{ child.productCount }}</span>
            </a>
          }
        </nav>
      }
    </header>

    @if (unknown()) {
      <div class="state-block">
        <p class="state-block__title">הקטגוריה הזו לא נמצאה</p>
        <a class="btn btn--secondary" routerLink="/">חזרה לחנות</a>
      </div>
    } @else {
      <app-catalog-grid [category]="slug() ?? null" />
    }
  `,
  host: { class: 'page-enter' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CategoryPage {
  protected readonly categories = inject(CategoryStore);
  /** Route parameter (component input binding). */
  readonly slug = input<string | undefined>(undefined);

  protected readonly entry = computed(() => this.categories.find(this.slug()));
  protected readonly unknown = computed(
    () => !!this.slug() && this.categories.status() === 'ready' && !this.entry(),
  );
  protected readonly title = computed(() =>
    this.slug() ? (this.entry()?.node.nameHe ?? '') : 'כל הקטלוג',
  );
  protected readonly count = computed(() =>
    this.slug() ? (this.entry()?.node.productCount ?? null) : null,
  );
  /** Children of this category; for a leaf, its siblings (so the shopper can move sideways). */
  protected readonly chipsParent = computed<CategoryNode | null>(() => {
    const entry = this.entry();
    if (!entry) return null;
    return entry.node.children.length ? entry.node : entry.parent;
  });
  protected readonly chips = computed(
    () => this.chipsParent()?.children ?? (this.slug() ? [] : this.categories.roots()),
  );

  constructor() {
    this.categories.load();
  }
}

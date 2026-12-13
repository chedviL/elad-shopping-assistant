import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';

import { ColorOption, ImageRef, ProductSummary } from '../core/api/catalog.models';
import { ProductCard as ChatCard } from '../core/api/conversation.models';
import { LayoutService, cardKey } from '../core/layout/layout.service';
import { Price } from '../shared/price';
import { ProductImage } from '../shared/product-image';

/** What a storefront card shows, from either a catalog summary or a recommendation (one SKU either way). */
export interface CardView {
  productId: string;
  variantId: string | null;
  slug: string | null;
  name: string;
  brand: string | null;
  description: string | null;
  /** "לבן · מידה 38" for a recommended SKU; null for a catalog card (its colors are shown as swatches). */
  variantLabel: string | null;
  hex: string | null;
  effectivePrice: string | null;
  regularPrice: string | null;
  onSale: boolean;
  priceFrom: boolean;
  colors: ColorOption[];
  image: ImageRef | null;
  inStock: boolean | null;
  recommended: boolean;
}

export function fromSummary(p: ProductSummary): CardView {
  const hex = p.colors.find((c) => c.code === p.variant.colorCode)?.hex ?? null;
  return {
    productId: p.productId,
    variantId: p.variant.variantId,
    slug: p.slug,
    name: p.nameHe,
    brand: p.brand,
    description: p.descriptionHe,
    variantLabel: null,
    hex,
    effectivePrice: p.variant.effectivePrice,
    regularPrice: p.variant.regularPrice,
    onSale: p.variant.onSale,
    priceFrom: p.priceFrom,
    colors: p.colors,
    image: p.variant.image,
    inStock: p.inStock,
    recommended: false,
  };
}

export function fromRecommendation(c: ChatCard): CardView {
  return {
    productId: c.productId,
    variantId: c.variantId,
    slug: c.productSlug,
    name: c.nameHe,
    brand: null,
    description: null,
    variantLabel: variantLabel(c),
    hex: null,
    effectivePrice: c.effectivePrice,
    regularPrice: c.regularPrice,
    onSale: c.onSale,
    priceFrom: false,
    colors: [],
    image: c.image,
    inStock: null,
    recommended: true,
  };
}

export function variantLabel(c: { colorName: string | null; sizeLabel: string | null }): string | null {
  const parts = [c.colorName, c.sizeLabel ? `מידה ${c.sizeLabel}` : null].filter((p): p is string => !!p);
  return parts.length ? parts.join(' · ') : null;
}

const MAX_SWATCHES = 5;

@Component({
  selector: 'app-product-card',
  imports: [RouterLink, Price, ProductImage],
  template: `
    @let c = card();
    <a
      class="pcard__link"
      [routerLink]="c.slug ? ['/p', c.slug] : null"
      [queryParams]="queryParams()"
      (mouseenter)="point(true)"
      (mouseleave)="point(false)"
      (focus)="point(true)"
      (blur)="point(false)"
    >
      <div class="pcard__media">
        <app-product-image
          [image]="c.image"
          [hex]="c.hex"
          [caption]="c.variantLabel"
          [fallbackAlt]="c.name"
          [priority]="priority()"
          (expired)="imageExpired.emit()"
        />
        @if (number(); as n) {
          <span class="rank-badge" [attr.aria-label]="'המלצה ' + n">{{ n }}</span>
        }
        @if (c.inStock === false) {
          <span class="pcard__flag">אזל מהמלאי</span>
        }
      </div>
      <div class="pcard__body">
        @if (c.brand) {
          <p class="pcard__brand">{{ c.brand }}</p>
        }
        <h3 class="pcard__name">{{ c.name }}</h3>
        @if (c.variantLabel) {
          <p class="pcard__variant">{{ c.variantLabel }}</p>
        }
        @if (c.description && showDescription()) {
          <p class="pcard__desc">{{ c.description }}</p>
        }
        <div class="pcard__foot">
          <app-price [effective]="c.effectivePrice" [regular]="c.regularPrice" [onSale]="c.onSale" [from]="c.priceFrom" />
          @if (swatches().length) {
            <ul class="swatches" [attr.aria-label]="'צבעים: ' + colorNames()">
              @for (color of swatches(); track color.code) {
                <li class="swatch" [style.background]="color.hex" [attr.title]="color.nameHe"></li>
              }
              @if (extraColors() > 0) {
                <li class="swatches__more">+{{ extraColors() }}</li>
              }
            </ul>
          }
        </div>
      </div>
    </a>
  `,
  host: {
    class: 'pcard',
    '[class.pcard--linked]': 'linked()',
    '[class.pcard--recommended]': 'card().recommended',
  },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductCardComponent {
  private readonly layout = inject(LayoutService);
  readonly card = input.required<CardView>();
  /** Position in the active recommendation list (1-based), only for recommendations. */
  readonly number = input<number | null>(null);
  readonly priority = input(false);
  readonly showDescription = input(true);
  readonly imageExpired = output<void>();

  protected readonly key = computed(() => cardKey(this.card().productId, this.card().variantId));
  protected readonly linked = computed(() => this.card().recommended && this.layout.highlighted() === this.key());
  protected readonly swatches = computed(() => this.card().colors.slice(0, MAX_SWATCHES));
  protected readonly extraColors = computed(() => Math.max(this.card().colors.length - MAX_SWATCHES, 0));
  protected readonly colorNames = computed(() => this.card().colors.map((c) => c.nameHe).join(', '));
  protected readonly queryParams = computed(() => {
    const c = this.card();
    if (!c.variantId) return null;
    return c.recommended ? { variant: c.variantId, from: 'rec' } : { variant: c.variantId };
  });

  protected point(on: boolean): void {
    if (!this.card().recommended) return;
    if (on) this.layout.highlighted.set(this.key());
    else if (this.layout.highlighted() === this.key()) this.layout.highlighted.set(null);
  }
}

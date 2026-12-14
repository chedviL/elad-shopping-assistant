import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { Title } from '@angular/platform-browser';
import { Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';

import { ConversationStore } from '../advisor/conversation.store';
import { toApiFailure } from '../core/api/api-error';
import { CatalogApi } from '../core/api/catalog-api';
import { ProductDetails, ProductImageEntry, Variant } from '../core/api/catalog.models';
import { LayoutService } from '../core/layout/layout.service';
import { WorkspaceScroll } from '../core/layout/workspace-scroll.service';
import { Icon } from '../shared/icon';
import { Price, formatPrice } from '../shared/price';
import { ProductImage } from '../shared/product-image';

/**
 * The product page, read live from the server. The selected color + size always resolve to ONE existing SKU, and the
 * price, availability and photo shown are that SKU's. Arriving from a recommendation pre-selects the recommended SKU.
 * Combinations that do not exist cannot be chosen; sold-out ones can be viewed and say so.
 */
@Component({
  selector: 'app-product-page',
  imports: [RouterLink, Icon, Price, ProductImage],
  template: `
    @switch (status()) {
      @case ('loading') {
        <div class="pdp" aria-busy="true" aria-label="טוען את פרטי המוצר">
          <div class="pdp__gallery"><div class="skeleton skeleton--media"></div></div>
          <div class="pdp__info">
            <div class="skeleton skeleton--line skeleton--short"></div>
            <div class="skeleton skeleton--title"></div>
            <div class="skeleton skeleton--line"></div>
            <div class="skeleton skeleton--line"></div>
          </div>
        </div>
      }
      @case ('not_found') {
        <div class="state-block">
          <p class="state-block__title">המוצר הזה כבר לא זמין בחנות</p>
          <p class="state-block__text">ייתכן שהוסר מהקטלוג מאז שהוצג.</p>
          <a class="btn btn--secondary" routerLink="/">חזרה לחנות</a>
        </div>
      }
      @case ('error') {
        <div class="state-block" role="alert">
          <p class="state-block__title">לא הצלחנו לטעון את המוצר</p>
          <button type="button" class="btn btn--secondary" (click)="load()">ניסיון נוסף</button>
        </div>
      }
      @default {
        @if (product(); as p) {
          <nav class="pdp-nav" aria-label="ניווט">
            <button type="button" class="back-link" (click)="back()">
              <app-icon name="arrow-right" [size]="16" />
              {{ fromRecommendation() && store.activeList() ? 'חזרה להמלצות' : 'חזרה' }}
            </button>
            <ol class="breadcrumb">
              <li><a routerLink="/">החנות</a></li>
              @for (c of p.breadcrumb; track c.slug) {
                <li>
                  <app-icon name="chevron-left" [size]="14" /><a [routerLink]="['/c', c.slug]">{{
                    c.nameHe
                  }}</a>
                </li>
              }
            </ol>
          </nav>

          <article class="pdp">
            <div class="pdp__gallery">
              <div class="pdp__main-image">
                <!-- One image element for the whole visit: a new color crossfades over the previous photo. -->
                <app-product-image
                  [image]="mainImage()"
                  [hex]="selectedHex()"
                  [caption]="selectedColorName()"
                  [fallbackAlt]="p.nameHe"
                  [priority]="true"
                  (expired)="imageExpired()"
                />
              </div>
              @if (gallery().length > 1) {
                <div class="pdp__thumbs" role="group" aria-label="תמונות נוספות">
                  @for (img of gallery(); track $index; let i = $index) {
                    <button
                      type="button"
                      class="pdp__thumb"
                      [class.is-selected]="i === imageIndex()"
                      [attr.aria-pressed]="i === imageIndex()"
                      [attr.aria-label]="img.altText"
                      (click)="imageIndex.set(i)"
                    >
                      <app-product-image [image]="img" [hex]="selectedHex()" />
                    </button>
                  }
                </div>
              }
            </div>

            <div class="pdp__info">
              @if (p.brand) {
                <p class="pdp__brand">{{ p.brand }}</p>
              }
              <h1 class="pdp__name">{{ p.nameHe }}</h1>

              @if (selected(); as v) {
                <div class="pdp__price-row">
                  <app-price
                    size="large"
                    [effective]="v.effectivePrice"
                    [regular]="v.regularPrice"
                    [onSale]="v.onSale"
                  />
                  <span class="stock" [class.stock--out]="!v.inStock">
                    <span class="stock__dot" aria-hidden="true"></span>
                    {{ v.inStock ? 'במלאי' : 'אזל מהמלאי' }}
                  </span>
                </div>
                @if (isRecommendedVariant()) {
                  <p class="pdp__rec-note">
                    <app-icon name="check" [size]="16" />
                    זה הצבע{{ v.sizeLabel ? ' והמידה' : '' }} שהיועץ המליץ עליהם
                  </p>
                }
                @if (priceChangedFrom(); as was) {
                  <p class="pdp__snapshot-note">
                    המחיר עודכן מאז ההמלצה (בשיחה הוצג {{ was }}). המחיר כאן הוא העדכני.
                  </p>
                }
              }

              @if (p.colors.length) {
                <fieldset class="option-group">
                  <legend class="option-group__label">
                    צבע: <strong>{{ selectedColorName() }}</strong>
                  </legend>
                  <div class="color-options">
                    @for (c of p.colors; track c.code) {
                      <button
                        type="button"
                        class="color-option"
                        [class.is-selected]="c.code === selectedColor()"
                        [class.is-unavailable]="!colorInStock(c.code)"
                        [attr.aria-pressed]="c.code === selectedColor()"
                        [attr.aria-label]="c.nameHe + (colorInStock(c.code) ? '' : ', אזל מהמלאי')"
                        [attr.title]="c.nameHe"
                        (click)="chooseColor(c.code)"
                      >
                        <span class="color-option__swatch" [style.background]="c.hex"></span>
                      </button>
                    }
                  </div>
                </fieldset>
              }

              @if (p.sizes.length) {
                <fieldset class="option-group">
                  <legend class="option-group__label">
                    מידה: <strong>{{ selectedSize() ?? 'יש לבחור' }}</strong>
                  </legend>
                  <div class="size-options">
                    @for (s of p.sizes; track s.label) {
                      @let v = variantFor(selectedColor(), s.label);
                      <button
                        type="button"
                        class="size-option"
                        dir="ltr"
                        [class.is-selected]="s.label === selectedSize()"
                        [class.is-soldout]="v && !v.inStock"
                        [disabled]="!v"
                        [attr.aria-pressed]="s.label === selectedSize()"
                        [attr.aria-label]="
                          'מידה ' +
                          s.label +
                          (!v ? ', לא קיימת בצבע הזה' : v.inStock ? '' : ', אזלה מהמלאי')
                        "
                        (click)="chooseSize(s.label)"
                      >
                        {{ s.label }}
                      </button>
                    }
                  </div>
                </fieldset>
              }

              <div class="pdp__ask">
                <button type="button" class="btn btn--primary btn--block" (click)="ask()">
                  <app-icon name="chat" [size]="18" />
                  לשאול את היועץ על המוצר
                </button>
                <p class="pdp__ask-hint">היועץ יקבל את שם המוצר, הצבע והמידה שבחרתם.</p>
              </div>

              <section class="pdp__section" aria-labelledby="pdp-desc">
                <h2 id="pdp-desc" class="pdp__section-title">על המוצר</h2>
                <p class="pdp__description">{{ p.descriptionHe }}</p>
              </section>

              @if (p.attributes.length) {
                <section class="pdp__section" aria-labelledby="pdp-specs">
                  <h2 id="pdp-specs" class="pdp__section-title">מפרט</h2>
                  <dl class="specs">
                    @for (a of p.attributes; track a.key) {
                      <div class="specs__row">
                        <dt>{{ a.labelHe }}</dt>
                        <dd>{{ a.value }}</dd>
                      </div>
                    }
                  </dl>
                </section>
              }
              @if (selected(); as v) {
                <p class="pdp__sku">
                  מק״ט <span dir="ltr">{{ v.sku }}</span>
                </p>
              }
            </div>
          </article>
        }
      }
    }
  `,
  host: { class: 'page-enter' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductPage {
  private readonly api = inject(CatalogApi);
  private readonly router = inject(Router);
  private readonly title = inject(Title);
  private readonly layout = inject(LayoutService);
  private readonly scroll = inject(WorkspaceScroll);
  protected readonly store = inject(ConversationStore);

  // Route parameters (component input binding).
  readonly slug = input.required<string>();
  readonly variant = input<string | undefined>(undefined);
  readonly from = input<string | undefined>(undefined);

  protected readonly product = signal<ProductDetails | null>(null);
  protected readonly status = signal<'loading' | 'ready' | 'error' | 'not_found'>('loading');
  protected readonly selectedColor = signal<string | null>(null);
  protected readonly selectedSize = signal<string | null>(null);
  protected readonly imageIndex = signal(0);
  /** The SKU the recommendation was about (kept even if the customer then picks another one). */
  private readonly recommendedVariantId = signal<string | null>(null);
  private request: Subscription | null = null;
  private imagesRefreshed = false;

  protected readonly fromRecommendation = computed(() => this.from() === 'rec');

  protected readonly selected = computed<Variant | null>(() =>
    this.variantFor(this.selectedColor(), this.selectedSize()),
  );

  protected readonly selectedColorName = computed(
    () => this.product()?.colors.find((c) => c.code === this.selectedColor())?.nameHe ?? null,
  );
  protected readonly selectedHex = computed(
    () => this.product()?.colors.find((c) => c.code === this.selectedColor())?.hex ?? null,
  );

  /** The photos of the selected color; if that color has none, the general photos. Never another color's photo. */
  protected readonly gallery = computed<ProductImageEntry[]>(() => {
    const images = this.product()?.images ?? [];
    const own = images.filter((i) => i.colorCode !== null && i.colorCode === this.selectedColor());
    return own.length ? own : images.filter((i) => i.colorCode === null);
  });
  protected readonly mainImage = computed(
    () => this.gallery()[this.imageIndex()] ?? this.gallery()[0] ?? null,
  );

  protected readonly isRecommendedVariant = computed(
    () =>
      this.fromRecommendation() &&
      !!this.selected() &&
      this.selected()!.variantId === this.recommendedVariantId(),
  );

  /** The live price differs from what the recommendation showed then: say which one is current. */
  protected readonly priceChangedFrom = computed(() => {
    const v = this.selected();
    if (!v || !this.isRecommendedVariant()) return null;
    const card = this.store
      .messages()
      .flatMap((m) => m.products)
      .reverse()
      .find((c) => c.variantId === v.variantId);
    return card?.effectivePrice && card.effectivePrice !== v.effectivePrice
      ? formatPrice(card.effectivePrice)
      : null;
  });

  constructor() {
    effect(() => {
      this.slug();
      untracked(() => this.load());
    });
    effect(() => {
      const p = this.product();
      if (p) this.title.setTitle(`${p.nameHe} · FORMA`);
    });
    // Another card of the same product (e.g. a second recommended color) was opened while this page is shown.
    effect(() => {
      const wanted = this.variant();
      const fromRec = this.fromRecommendation();
      untracked(() => {
        const v = this.product()?.variants.find((x) => x.variantId === wanted);
        if (!v || this.selected()?.variantId === wanted) return;
        this.selectedColor.set(v.colorCode);
        this.selectedSize.set(v.sizeLabel);
        this.imageIndex.set(0);
        if (fromRec) this.recommendedVariantId.set(v.variantId);
      });
    });
  }

  load(): void {
    this.request?.unsubscribe();
    this.status.set('loading');
    this.imagesRefreshed = false;
    this.request = this.api.product(this.slug()).subscribe({
      next: (product) => {
        this.product.set(product);
        const wanted = untracked(() => this.variant());
        const start =
          product.variants.find((v) => v.variantId === wanted) ??
          product.variants.find((v) => v.variantId === product.defaultVariantId);
        this.recommendedVariantId.set(this.fromRecommendation() && wanted ? wanted : null);
        this.selectedColor.set(start?.colorCode ?? null);
        this.selectedSize.set(start?.sizeLabel ?? null);
        this.imageIndex.set(0);
        this.status.set('ready');
      },
      error: (error: unknown) =>
        this.status.set(toApiFailure(error).status === 404 ? 'not_found' : 'error'),
    });
  }

  protected variantFor(color: string | null, size: string | null): Variant | null {
    return (
      this.product()?.variants.find((v) => v.colorCode === color && v.sizeLabel === size) ?? null
    );
  }

  protected colorInStock(color: string): boolean {
    return this.product()?.variants.some((v) => v.colorCode === color && v.inStock) ?? false;
  }

  protected chooseColor(color: string): void {
    const p = this.product();
    if (!p || color === this.selectedColor()) return;
    this.selectedColor.set(color);
    this.imageIndex.set(0);
    // Keep the size when that SKU exists in the new color; otherwise the first in-stock size of the color.
    if (p.sizes.length && !this.variantFor(color, this.selectedSize())) {
      const options = p.variants.filter((v) => v.colorCode === color);
      this.selectedSize.set((options.find((v) => v.inStock) ?? options[0])?.sizeLabel ?? null);
    }
    this.syncUrl();
  }

  protected chooseSize(size: string): void {
    if (!this.variantFor(this.selectedColor(), size)) return;
    this.selectedSize.set(size);
    this.syncUrl();
  }

  protected ask(): void {
    const p = this.product();
    if (!p) return;
    const v = this.selected();
    this.store.askAbout({
      productId: p.productId,
      slug: p.slug,
      nameHe: p.nameHe,
      variantId: v?.variantId ?? null,
      colorName: this.selectedColorName(),
      sizeLabel: v?.sizeLabel ?? null,
      image: this.mainImage(),
    });
    this.layout.openAdvisor();
  }

  protected back(): void {
    if (this.fromRecommendation() && this.store.activeList()) {
      this.scroll.showRecommendations();
      return;
    }
    void this.router.navigateByUrl(this.scroll.lastListing());
  }

  protected imageExpired(): void {
    if (this.imagesRefreshed) return;
    this.imagesRefreshed = true;
    this.api.product(this.slug()).subscribe({
      next: (fresh) => this.product.update((p) => (p ? { ...p, images: fresh.images } : p)),
    });
  }

  /** The selected SKU goes into the address (replacing the entry), so a reload or a shared link shows the same SKU. */
  private syncUrl(): void {
    const v = this.selected();
    void this.router.navigate([], {
      queryParams: { variant: v?.variantId ?? null },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
  }
}

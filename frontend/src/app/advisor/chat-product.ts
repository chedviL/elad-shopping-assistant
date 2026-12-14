import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';

import { ProductCard } from '../core/api/conversation.models';
import { LayoutService, cardKey } from '../core/layout/layout.service';
import { Icon } from '../shared/icon';
import { Price } from '../shared/price';
import { ProductImage } from '../shared/product-image';
import { variantLabel } from '../store/product-card';
import { ConversationStore } from './conversation.store';

/**
 * A recommended SKU inside the conversation, in one of two shapes that adapt to the advisor's real width (container
 * queries in styles.css, never the viewport):
 * - `pick`: one product with the paragraph the server tied to it (blocks: the card comes right before the first
 *   paragraph that talks about it, by product id). Photo beside the advisor's words when there is room, the words above
 *   a compact product line when there is not. The paragraph stays the advisor's text: not a link, not cut.
 * - `tile`: one product of a group (several cards before one shared paragraph, or a reply without blocks).
 * Every link opens the product in the store with this exact SKU selected; pointing at it lights up its twin in the
 * store's recommendations.
 */
@Component({
  selector: 'app-chat-product',
  imports: [RouterLink, Icon, Price, ProductImage],
  template: `
    @let c = card();
    @if (shape() === 'pick') {
      <div
        class="cpick"
        [class.is-linked]="linked()"
        [class.cpick--featured]="featured()"
        [class.cpick--solo]="!text()"
      >
        <a
          class="cpick__media"
          tabindex="-1"
          aria-hidden="true"
          [routerLink]="link()"
          [queryParams]="params()"
          (click)="opened()"
          (mouseenter)="point(true)"
          (mouseleave)="point(false)"
        >
          <app-product-image
            [image]="c.image"
            [fallbackAlt]="c.nameHe"
            (expired)="store.imageExpired()"
          />
          @if (number(); as n) {
            <span class="rank-badge" aria-hidden="true">{{ n }}</span>
          }
        </a>
        @if (text(); as t) {
          <p class="cpick__text">{{ t }}</p>
        }
        <a
          class="cpick__product"
          [routerLink]="link()"
          [queryParams]="params()"
          (click)="opened()"
          (mouseenter)="point(true)"
          (mouseleave)="point(false)"
          (focus)="point(true)"
          (blur)="point(false)"
        >
          <span class="cpick__thumb" aria-hidden="true">
            <app-product-image [image]="c.image" [fallbackAlt]="c.nameHe" />
            @if (number(); as n) {
              <span class="rank-badge rank-badge--small">{{ n }}</span>
            }
          </span>
          <span class="cpick__info">
            @if (number(); as n) {
              <span class="visually-hidden">המלצה {{ n }}:</span>
            }
            <span class="cpick__name">{{ c.nameHe }}</span>
            @if (label()) {
              <span class="cpick__variant">{{ label() }}</span>
            }
          </span>
          <app-price
            class="cpick__price"
            size="small"
            [effective]="c.effectivePrice"
            [regular]="c.regularPrice"
            [onSale]="c.onSale"
          />
          <span class="cpick__go" aria-hidden="true">
            <span class="cpick__go-text">לצפייה</span>
            <app-icon name="chevron-left" [size]="16" />
          </span>
        </a>
      </div>
    } @else {
      <a
        class="ctile"
        [class.is-linked]="linked()"
        [routerLink]="link()"
        [queryParams]="params()"
        (click)="opened()"
        (mouseenter)="point(true)"
        (mouseleave)="point(false)"
        (focus)="point(true)"
        (blur)="point(false)"
      >
        <span class="ctile__media">
          <app-product-image
            [image]="c.image"
            [fallbackAlt]="c.nameHe"
            (expired)="store.imageExpired()"
          />
          @if (number(); as n) {
            <span class="rank-badge" aria-hidden="true">{{ n }}</span>
          }
        </span>
        <span class="ctile__body">
          @if (number(); as n) {
            <span class="visually-hidden">המלצה {{ n }}:</span>
          }
          <span class="ctile__name">{{ c.nameHe }}</span>
          @if (label()) {
            <span class="ctile__variant">{{ label() }}</span>
          }
          <app-price
            size="small"
            [effective]="c.effectivePrice"
            [regular]="c.regularPrice"
            [onSale]="c.onSale"
          />
        </span>
      </a>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ChatProduct {
  private readonly layout = inject(LayoutService);
  protected readonly store = inject(ConversationStore);
  readonly card = input.required<ProductCard>();
  readonly shape = input<'pick' | 'tile'>('tile');
  /** The verified paragraph the server tied to this card (pick only). */
  readonly text = input<string | null>(null);
  /** Position in the active list (1-based); null for an older list. */
  readonly number = input<number | null>(null);
  /** The only product of its reply: a larger photo when there is room. */
  readonly featured = input(false);

  protected readonly label = computed(() => variantLabel(this.card()));
  protected readonly link = computed(() =>
    this.card().productSlug ? ['/p', this.card().productSlug] : null,
  );
  protected readonly params = computed(() =>
    this.card().variantId ? { variant: this.card().variantId, from: 'rec' } : null,
  );
  private readonly key = computed(() => cardKey(this.card().productId, this.card().variantId));
  protected readonly linked = computed(() => this.layout.highlighted() === this.key());

  protected point(on: boolean): void {
    if (on) this.layout.highlighted.set(this.key());
    else if (this.layout.highlighted() === this.key()) this.layout.highlighted.set(null);
  }

  protected opened(): void {
    this.layout.highlighted.set(null);
    if (this.layout.compact()) this.layout.closeSheet();
  }
}

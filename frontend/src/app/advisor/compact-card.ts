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
 * A recommended SKU inside the conversation: small photo, name, color/size, price. The whole card opens the product in
 * the store with that SKU selected; pointing at it lights up the same card in the store's recommendations.
 */
@Component({
  selector: 'app-compact-card',
  imports: [RouterLink, Icon, Price, ProductImage],
  template: `
    @let c = card();
    <a
      class="ccard"
      [class.is-linked]="linked()"
      [routerLink]="c.productSlug ? ['/p', c.productSlug] : null"
      [queryParams]="c.variantId ? { variant: c.variantId, from: 'rec' } : null"
      (click)="opened()"
      (mouseenter)="point(true)"
      (mouseleave)="point(false)"
      (focus)="point(true)"
      (blur)="point(false)"
    >
      <span class="ccard__media">
        <app-product-image [image]="c.image" [fallbackAlt]="c.nameHe" (expired)="store.imageExpired()" />
      </span>
      <span class="ccard__body">
        <span class="ccard__name">{{ c.nameHe }}</span>
        @if (label()) {
          <span class="ccard__variant">{{ label() }}</span>
        }
        <app-price size="small" [effective]="c.effectivePrice" [regular]="c.regularPrice" [onSale]="c.onSale" />
      </span>
      @if (number(); as n) {
        <span class="rank-badge rank-badge--small" [attr.aria-label]="'המלצה ' + n">{{ n }}</span>
      }
      <app-icon class="ccard__go" name="chevron-left" [size]="16" />
    </a>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CompactCard {
  private readonly layout = inject(LayoutService);
  protected readonly store = inject(ConversationStore);
  readonly card = input.required<ProductCard>();
  readonly number = input<number | null>(null);

  protected readonly label = computed(() => variantLabel(this.card()));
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

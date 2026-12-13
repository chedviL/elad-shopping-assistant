import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * Shows a price exactly as the server sent it ("279.90" → "279.90 ₪"; whole shekels drop ".00").
 * Formatting only: no arithmetic, no discount percentage. The regular price appears only when the server says the SKU
 * is on sale.
 */
@Component({
  selector: 'app-price',
  template: `
    @if (prefix()) {
      <span class="price__prefix">{{ prefix() }}</span>
    }
    <span class="price__now" [class.price__now--sale]="onSale()" dir="ltr">{{ format(effective()) }}</span>
    @if (onSale() && regular()) {
      <span class="visually-hidden">במקום</span>
      <s class="price__was" dir="ltr">{{ format(regular()) }}</s>
    }
  `,
  host: { class: 'price', '[class.price--large]': "size() === 'large'", '[class.price--small]': "size() === 'small'" },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Price {
  readonly effective = input.required<string | null>();
  readonly regular = input<string | null>(null);
  readonly onSale = input(false);
  readonly from = input(false);
  readonly size = input<'small' | 'normal' | 'large'>('normal');
  protected readonly prefix = computed(() => (this.from() ? 'החל מ־' : ''));

  protected format(value: string | null): string {
    return formatPrice(value);
  }
}

export function formatPrice(value: string | null): string {
  if (!value) return '';
  const trimmed = value.endsWith('.00') ? value.slice(0, -3) : value;
  return `${trimmed} ₪`;
}

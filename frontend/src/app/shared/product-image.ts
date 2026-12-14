import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';

import { ImageRef } from '../core/api/catalog.models';

/**
 * A catalog photo in a fixed 4:5 frame (space reserved before it loads, never stretched, never cropped: the product
 * photos already have a 4:5 studio background). No URL, or a URL that fails, shows a quiet placeholder tinted with the
 * SKU's real color — never a photo of another color or another product. A failed URL is reported once (it may be an
 * expired signed URL) so the owner can fetch fresh data.
 */
@Component({
  selector: 'app-product-image',
  template: `
    @if (under(); as previous) {
      <img
        class="pimg__under"
        [src]="previous"
        alt=""
        aria-hidden="true"
        decoding="async"
        width="1200"
        height="1500"
      />
    }
    @if (src(); as url) {
      <img
        [src]="url"
        [alt]="alt()"
        [attr.loading]="priority() ? 'eager' : 'lazy'"
        [attr.fetchpriority]="priority() ? 'high' : null"
        decoding="async"
        width="1200"
        height="1500"
        [class.is-loaded]="loaded()"
        (load)="onLoad(url)"
        (error)="failed()"
      />
    } @else {
      <div class="pimg__placeholder" role="img" [attr.aria-label]="alt() || 'אין תמונה זמינה'">
        <span class="pimg__swatch" [style.background]="hex() || null" aria-hidden="true"></span>
        @if (caption()) {
          <span class="pimg__caption" aria-hidden="true">{{ caption() }}</span>
        }
      </div>
    }
  `,
  host: { class: 'pimg', '[class.pimg--plain]': '!src()', '[style.--tint]': 'hex()' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductImage {
  readonly image = input<ImageRef | null>(null);
  /** The SKU's color, for the placeholder tint. */
  readonly hex = input<string | null>(null);
  readonly caption = input<string | null>(null);
  readonly fallbackAlt = input('');
  readonly priority = input(false);
  readonly expired = output<void>();

  protected readonly loaded = signal(false);
  private readonly broken = signal<string | null>(null);
  /** The photo shown before the current one: kept underneath until the new one has loaded (no blank flash). */
  protected readonly under = signal<string | null>(null);
  private shown: string | null = null;
  private underTimer: ReturnType<typeof setTimeout> | null = null;

  protected readonly src = computed(() => {
    const url = this.image()?.url ?? null;
    return url && url !== this.broken() ? url : null;
  });
  protected readonly alt = computed(() => this.image()?.altText || this.fallbackAlt());

  constructor() {
    // A new URL (e.g. after a refresh) fades in again once it loads. Keyed on the URL string, not the input object:
    // the same photo arriving as a new object (the list re-set after a cancel or a reload) fires no new load event,
    // so resetting then would leave it invisible.
    effect(() => {
      const url = this.src();
      untracked(() => {
        this.loaded.set(false);
        if (this.underTimer) clearTimeout(this.underTimer);
        // Another photo of the same frame (a color change): show the old one until the new one is ready.
        this.under.set(this.shown && url && this.shown !== url ? this.shown : null);
        // On a slow connection the old color must not stand in for the new one: it gives way after a moment.
        if (this.under()) this.underTimer = setTimeout(() => this.under.set(null), 900);
      });
    });
    inject(DestroyRef).onDestroy(() => this.underTimer && clearTimeout(this.underTimer));
  }

  protected onLoad(url: string): void {
    this.loaded.set(true);
    this.shown = url;
    // Remove the old photo once the new one has faded in over it.
    if (this.under()) {
      if (this.underTimer) clearTimeout(this.underTimer);
      this.underTimer = setTimeout(() => this.under.set(null), 420);
    }
  }

  protected failed(): void {
    const url = this.image()?.url ?? null;
    if (!url || this.broken() === url) return;
    this.broken.set(url);
    this.expired.emit();
  }
}

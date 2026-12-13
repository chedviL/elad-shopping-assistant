import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';

export type AdvisorMode = 'open' | 'focus' | 'collapsed';

const MODE_KEY = 'forma.advisorMode';
/** Below this width the store and the advisor no longer fit side by side: the advisor becomes a full sheet. */
export const COMPACT_QUERY = '(max-width: 899.98px)';

/**
 * UI layout state only (no business data): the advisor's desktop mode (a saved preference), whether the compact
 * (mobile/tablet) sheet is open, and which product card is being pointed at (to light up its twin card).
 */
@Injectable({ providedIn: 'root' })
export class LayoutService {
  readonly mode = signal<AdvisorMode>(readMode());
  readonly compact = signal(matches(COMPACT_QUERY));
  readonly sheetOpen = signal(false);
  /** `${productId}:${variantId}` of the card under the pointer or focus, in the conversation or in the store. */
  readonly highlighted = signal<string | null>(null);
  /** Incremented to ask the composer to take focus. */
  readonly composerFocus = signal(0);

  readonly advisorVisible = computed(() => (this.compact() ? this.sheetOpen() : this.mode() !== 'collapsed'));

  constructor() {
    if (typeof window === 'undefined' || !window.matchMedia) return;
    const query = window.matchMedia(COMPACT_QUERY);
    const listener = (event: MediaQueryListEvent) => this.compact.set(event.matches);
    query.addEventListener('change', listener);
    inject(DestroyRef).onDestroy(() => query.removeEventListener('change', listener));
  }

  setMode(mode: AdvisorMode): void {
    this.mode.set(mode);
    try {
      localStorage.setItem(MODE_KEY, mode);
    } catch {
      /* preference not saved */
    }
  }

  /** Opens the advisor wherever it is (sheet on compact screens, panel on desktop) and focuses the composer. */
  openAdvisor(): void {
    if (this.compact()) this.sheetOpen.set(true);
    else if (this.mode() === 'collapsed') this.setMode('open');
    this.composerFocus.update((n) => n + 1);
  }

  closeSheet(): void {
    this.sheetOpen.set(false);
  }
}

export function cardKey(productId: string, variantId: string | null): string {
  return `${productId}:${variantId ?? ''}`;
}

function readMode(): AdvisorMode {
  try {
    const saved = localStorage.getItem(MODE_KEY);
    return saved === 'focus' || saved === 'collapsed' ? saved : 'open';
  } catch {
    return 'open';
  }
}

function matches(query: string): boolean {
  return typeof window !== 'undefined' && !!window.matchMedia && window.matchMedia(query).matches;
}

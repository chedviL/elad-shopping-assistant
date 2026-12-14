import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';

import { ConversationStore } from '../advisor/conversation.store';
import { LayoutService } from '../core/layout/layout.service';
import { Icon } from '../shared/icon';
import { ProductCardComponent, fromRecommendation } from './product-card';

const OUTCOME_TEXT = {
  no_matches: 'לבקשה האחרונה לא נמצאו פריטים שעומדים בכל הדרישות.',
  insufficient_evidence: 'לבקשה האחרונה לא היה אפשר לאמת פריטים מתאימים בחנות.',
  incomplete_search: 'החיפוש האחרון לא הושלם, ולכן אין המלצות חדשות.',
} as const;

/**
 * The advisor's active list, at the top of the store. It changes only when the server says a reply replaced the list
 * (never on typing, thanks, clarifications or details of one product), in the server's order, numbered like in the
 * conversation. A search that found nothing says so, and the previous list is labelled as previous. The request itself
 * is not repeated here: it is in the conversation, and out of that context a quote is long and unclear.
 */
@Component({
  selector: 'app-recommendations',
  imports: [ProductCardComponent, Icon],
  template: `
    @let list = store.activeList();
    @let outcome = store.latestOutcome();
    @if (list || outcome) {
      <section id="recommendations" class="recs" aria-labelledby="recs-title">
        <header class="recs__head">
          <div class="recs__heading">
            <span class="recs__mark" aria-hidden="true"><span></span></span>
            <div>
              <p class="eyebrow eyebrow--brand">מהשיחה עם היועץ</p>
              <h2 id="recs-title" class="recs__title">
                {{ outcome && list ? 'ההמלצות הקודמות' : 'ההמלצות עבורך' }}
                @if (list) {
                  <span class="recs__count">{{
                    list.products.length === 1 ? 'פריט אחד' : list.products.length + ' פריטים'
                  }}</span>
                }
              </h2>
            </div>
          </div>
          @if (list) {
            <button
              type="button"
              class="btn btn--ghost btn--sm"
              (click)="collapsed.set(!collapsed())"
              [attr.aria-expanded]="!collapsed()"
              aria-controls="recs-grid"
            >
              {{ collapsed() ? 'הצגת ההמלצות' : 'הסתרה' }}
              <app-icon name="chevron-down" [size]="16" [class.is-flipped]="!collapsed()" />
            </button>
          }
        </header>

        @if (outcome) {
          <div class="notice notice--quiet" role="status">
            <app-icon name="info" [size]="18" />
            <p>
              {{ outcomeText() }}
              <button type="button" class="link-button" (click)="layout.openAdvisor()">
                לפרטים בשיחה
              </button>
            </p>
          </div>
        }

        @if (list) {
          <div
            id="recs-grid"
            class="recs__body"
            [class.is-collapsed]="collapsed()"
            [attr.inert]="collapsed() ? '' : null"
          >
            <div class="recs__clip">
              <div class="product-grid product-grid--recs" [class.is-previous]="!!outcome">
                @for (card of cards(); track card.key; let i = $index) {
                  <app-product-card
                    class="enter-rise"
                    [style.--i]="i"
                    [card]="card.view"
                    [number]="i + 1"
                    [priority]="i < 4"
                    [showDescription]="false"
                    (imageExpired)="store.imageExpired()"
                  />
                }
              </div>
            </div>
          </div>
        }
      </section>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Recommendations {
  protected readonly store = inject(ConversationStore);
  protected readonly layout = inject(LayoutService);
  protected readonly collapsed = signal(false);

  protected readonly cards = computed(() => {
    const list = this.store.activeList();
    return (list?.products ?? []).map((p, i) => ({
      key: `${list!.messageId}:${i}`,
      view: fromRecommendation(p),
    }));
  });

  protected readonly outcomeText = computed(() => {
    const outcome = this.store.latestOutcome();
    return outcome ? OUTCOME_TEXT[outcome.status] : '';
  });

  constructor() {
    // A new list is always shown open.
    effect(() => {
      this.store.listVersion();
      untracked(() => this.collapsed.set(false));
    });
  }
}

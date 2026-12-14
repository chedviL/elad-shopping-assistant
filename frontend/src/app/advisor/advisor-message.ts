import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';

import { Message, ProductCard } from '../core/api/conversation.models';
import { LayoutService } from '../core/layout/layout.service';
import { WorkspaceScroll } from '../core/layout/workspace-scroll.service';
import { Icon } from '../shared/icon';
import { ChatProduct } from './chat-product';
import { ConversationStore } from './conversation.store';

export interface NumberedCard {
  card: ProductCard;
  /** Position in the reply's products (0-based): the number shown is index + 1. */
  index: number;
}

/**
 * How a verified answer is shown, unit by unit, in the server's reading order:
 * - `text`: a paragraph that no card precedes (opening, a comparison after a group, the closing question);
 * - `pick`: ONE card and the paragraph right after it. The server puts every card immediately before the first
 *   paragraph that talks about it (matched by product id, docs/ANGULAR_API_HANDOFF.md), so that paragraph is about
 *   this card: the two are shown as one unit;
 * - `group`: several cards in a row and the paragraph after them, which is the first to talk about all of them
 *   (e.g. a comparison), or a group with no paragraph (cards the text never names; a reply without blocks).
 * The client never matches text to products by name, position or wording: only the server's block order counts.
 */
export type FlowUnit =
  | { kind: 'text'; text: string }
  | { kind: 'pick'; item: NumberedCard; text: string | null }
  | { kind: 'group'; items: NumberedCard[]; text: string | null };

/**
 * The answer laid out by its blocks, or null to show it the plain way (text, then the cards as one group). The server
 * promises every card exactly once in the order of products; if blocks break that promise (a card missing, unknown,
 * repeated or out of order) the plain layout is used, so a card can never disappear or change its number.
 */
export function flowUnits(message: Message): FlowUnit[] | null {
  const blocks = message.blocks;
  if (!blocks?.length) return null;
  const units: FlowUnit[] = [];
  let run: NumberedCard[] = [];
  let next = 0;
  const closeRun = (text: string | null) => {
    if (run.length === 1) units.push({ kind: 'pick', item: run[0], text });
    else if (run.length > 1) units.push({ kind: 'group', items: run, text });
    else if (text) units.push({ kind: 'text', text });
    run = [];
  };
  for (const block of blocks) {
    if (block.kind === 'text') {
      const text = block.text?.trim();
      if (text) closeRun(text);
    } else if (block.kind === 'product') {
      const card = message.products[next];
      if (!card || card.productId !== block.productId || card.variantId !== block.variantId)
        return null;
      run.push({ card, index: next });
      next++;
    } else {
      return null;
    }
  }
  closeRun(null);
  if (next !== message.products.length) return null;
  return units;
}

/** Plain paragraphs of a message without blocks (blank lines separate them; single new lines are kept by CSS). */
export function paragraphsOf(text: string): string[] {
  return text
    .split(/\n\s*\n/)
    .map((p) => p.trim())
    .filter(Boolean);
}

/** Each unit starts this much after the previous one; the last starts by 360ms, so with its 220ms fade the reply is whole by ~600ms. */
export function revealStepMs(unitCount: number): number {
  return unitCount > 1 ? Math.min(70, Math.floor(360 / (unitCount - 1))) : 0;
}

/**
 * One message. The assistant's verified text is plain text (interpolated, never HTML): blank lines separate paragraphs,
 * single new lines (list lines) are kept by CSS (white-space: pre-line). Cards keep the server's order. Only the list
 * that is active now carries numbers, so an old "2" can never be mistaken for an item of the new list.
 */
@Component({
  selector: 'app-advisor-message',
  imports: [ChatProduct, Icon],
  template: `
    @let m = message();
    @if (m.role === 'user') {
      <div class="msg msg--user">
        <p class="msg__bubble" dir="auto">{{ m.text }}</p>
      </div>
    } @else {
      <div
        class="msg msg--assistant"
        [class.msg--error]="m.kind === 'technical_error'"
        [class.is-previous]="isPreviousList()"
        [class.is-revealing]="revealing()"
        [style.--reveal-step]="revealStepMs(units().length) + 'ms'"
      >
        @if (isPreviousList()) {
          <p class="msg__note">
            <app-icon name="history" [size]="14" />
            רשימה קודמת
          </p>
        }
        @for (unit of units(); track $index; let n = $index) {
          @switch (unit.kind) {
            @case ('text') {
              <p class="msg__p" dir="auto" [style.--n]="n">{{ unit.text }}</p>
            }
            @case ('pick') {
              <app-chat-product
                class="msg__unit"
                [style.--n]="n"
                shape="pick"
                [card]="unit.item.card"
                [text]="unit.text"
                [number]="numberOf(unit.item)"
                [featured]="m.products.length === 1"
              />
            }
            @case ('group') {
              <div class="msg__unit msg__group" [style.--n]="n">
                @if (unit.text) {
                  <p class="msg__p" dir="auto">{{ unit.text }}</p>
                }
                <div class="cgroup" [attr.data-count]="unit.items.length">
                  @for (item of unit.items; track item.index) {
                    <app-chat-product [card]="item.card" [number]="numberOf(item)" />
                  }
                </div>
              </div>
            }
          }
        }
        @if (m.products.length && isActiveList()) {
          <button type="button" class="msg__store-link" (click)="showInStore()">
            <app-icon name="grid" [size]="15" />
            {{ layout.compact() ? 'להצגת ההמלצות בחנות' : 'מוצגות גם בחנות' }}
          </button>
        }
        @if (m.kind === 'technical_error') {
          <button
            type="button"
            class="btn btn--secondary btn--sm"
            (click)="store.resendAfterTechnicalError(m.id)"
            [disabled]="store.busy()"
          >
            <app-icon name="retry" [size]="16" />
            לשלוח שוב
          </button>
        }
      </div>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AdvisorMessage {
  protected readonly store = inject(ConversationStore);
  protected readonly layout = inject(LayoutService);
  private readonly scroll = inject(WorkspaceScroll);
  readonly message = input.required<Message>();

  /** Blocks when the server sent valid ones; otherwise the paragraphs, then all cards as one group. */
  protected readonly units = computed<FlowUnit[]>(() => {
    const m = this.message();
    const laidOut = flowUnits(m);
    if (laidOut) return laidOut;
    const units: FlowUnit[] = paragraphsOf(m.text).map((text) => ({ kind: 'text', text }));
    const items = m.products.map((card, index) => ({ card, index }));
    if (items.length === 1) units.push({ kind: 'pick', item: items[0], text: null });
    else if (items.length > 1) units.push({ kind: 'group', items, text: null });
    return units;
  });
  /** Only the reply that just arrived; the whole message is in the DOM from the start, the effect is CSS only. */
  protected readonly revealing = computed(() => this.store.revealMessageId() === this.message().id);
  protected readonly revealStepMs = revealStepMs;
  protected readonly isActiveList = computed(
    () => this.message().id === this.store.activeListMessageId(),
  );
  protected readonly isPreviousList = computed(
    () => this.message().listUpdate === 'replace' && !this.isActiveList(),
  );

  protected numberOf(item: NumberedCard): number | null {
    return this.isActiveList() ? item.index + 1 : null;
  }

  protected showInStore(): void {
    if (this.layout.compact()) this.layout.closeSheet();
    this.scroll.showRecommendations();
  }
}

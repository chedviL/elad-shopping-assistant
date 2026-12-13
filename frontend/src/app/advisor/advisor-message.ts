import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';

import { Message, ProductCard } from '../core/api/conversation.models';
import { LayoutService } from '../core/layout/layout.service';
import { WorkspaceScroll } from '../core/layout/workspace-scroll.service';
import { Icon } from '../shared/icon';
import { CompactCard } from './compact-card';
import { ConversationStore } from './conversation.store';

/**
 * One message. The assistant's verified text is plain text (interpolated, never HTML): blank lines separate paragraphs,
 * single new lines (list lines) are kept by CSS (white-space: pre-line).
 * When the server sends blocks, the answer is laid out in that order (paragraph, card, paragraph...); otherwise the text
 * comes first and the cards after it. Its cards keep the server's order. Only the list that is active now carries numbers, so an old "2" can never be
 * mistaken for an item of the new list.
 */
type FlowItem = { kind: 'text'; text: string } | { kind: 'card'; card: ProductCard; index: number };

/**
 * The answer laid out by its blocks, or null to show it the plain way. The server promises every card exactly once in
 * the order of products; if blocks break that promise (a card missing, unknown, repeated or out of order) the plain
 * layout is used, so a card can never disappear or change its number.
 */
export function layoutBlocks(message: Message): FlowItem[] | null {
  const blocks = message.blocks;
  if (!blocks?.length) return null;
  const items: FlowItem[] = [];
  let next = 0;
  for (const block of blocks) {
    if (block.kind === 'text') {
      const text = block.text?.trim();
      if (text) items.push({ kind: 'text', text });
    } else if (block.kind === 'product') {
      const card = message.products[next];
      if (!card || card.productId !== block.productId || card.variantId !== block.variantId) return null;
      items.push({ kind: 'card', card, index: next });
      next++;
    } else {
      return null;
    }
  }
  if (next !== message.products.length) return null;
  // Read as "what it is, then the product": a paragraph that follows a card is shown above it (numbers unchanged).
  const ordered: FlowItem[] = [];
  for (let i = 0; i < items.length; i++) {
    const item = items[i];
    const after = items[i + 1];
    if (item.kind === 'card' && after?.kind === 'text') {
      ordered.push(after, item);
      i++;
    } else {
      ordered.push(item);
    }
  }
  return ordered;
}

/** Each block starts this much after the previous one; the last starts by 440ms, so with its 160ms fade the reply is whole by ~600ms. */
export function revealStepMs(blockCount: number): number {
  return blockCount > 1 ? Math.min(80, Math.floor(440 / (blockCount - 1))) : 0;
}

@Component({
  selector: 'app-advisor-message',
  imports: [CompactCard, Icon],
  template: `
    @let m = message();
    @if (m.role === 'user') {
      <div class="msg msg--user">
        <p class="msg__bubble">{{ m.text }}</p>
      </div>
    } @else {
      <div class="msg msg--assistant" [class.msg--error]="m.kind === 'technical_error'">
        @if (flow(); as items) {
          <!-- The verified answer: each paragraph above the card it talks about (card order and numbers kept). -->
          <div
            class="msg__flow"
            [class.is-previous]="isPreviousList()"
            [class.is-revealing]="revealing()"
            [style.--reveal-step]="revealStepMs(items.length) + 'ms'"
          >
            @if (isPreviousList()) {
              <p class="msg__cards-note">רשימה קודמת</p>
            }
            @for (item of items; track $index; let n = $index) {
              @if (item.kind === 'text') {
                <p class="msg__flow-text" [style.--n]="n">{{ item.text }}</p>
              } @else {
                <app-compact-card class="msg__flow-card" [card]="item.card" [number]="isActiveList() ? item.index + 1 : null" [style.--n]="n" />
              }
            }
          </div>
        } @else {
          <div class="msg__text">
            @for (paragraph of paragraphs(); track $index) {
              <p>{{ paragraph }}</p>
            }
          </div>
          @if (m.products.length) {
            <div class="msg__cards" [class.is-previous]="isPreviousList()">
              @if (isPreviousList()) {
                <p class="msg__cards-note">רשימה קודמת</p>
              }
              @for (card of m.products; track $index; let i = $index) {
                <app-compact-card [card]="card" [number]="isActiveList() ? i + 1 : null" />
              }
            </div>
          }
        }
        @if (m.products.length && isActiveList()) {
          <button type="button" class="msg__store-link" (click)="showInStore()">
            <app-icon name="grid" [size]="16" />
            {{ layout.compact() ? 'הצגת ההמלצות בחנות' : 'מוצגות גם בחנות' }}
          </button>
        }
        @if (m.kind === 'technical_error') {
          <button type="button" class="btn btn--secondary btn--sm" (click)="store.resendAfterTechnicalError(m.id)" [disabled]="store.busy()">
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

  protected readonly paragraphs = computed(() =>
    this.message()
      .text.split(/\n\s*\n/)
      .map((p) => p.trim())
      .filter(Boolean),
  );
  protected readonly flow = computed(() => layoutBlocks(this.message()));
  /** Only the reply that just arrived; the whole message is in the DOM from the start, the effect is CSS only. */
  protected readonly revealing = computed(() => this.store.revealMessageId() === this.message().id);
  protected readonly revealStepMs = revealStepMs;
  protected readonly isActiveList = computed(() => this.message().id === this.store.activeListMessageId());
  protected readonly isPreviousList = computed(() => this.message().listUpdate === 'replace' && !this.isActiveList());

  protected showInStore(): void {
    if (this.layout.compact()) this.layout.closeSheet();
    this.scroll.showRecommendations();
  }
}

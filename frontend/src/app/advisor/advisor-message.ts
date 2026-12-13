import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';

import { Message } from '../core/api/conversation.models';
import { LayoutService } from '../core/layout/layout.service';
import { WorkspaceScroll } from '../core/layout/workspace-scroll.service';
import { Icon } from '../shared/icon';
import { CompactCard } from './compact-card';
import { ConversationStore } from './conversation.store';

/**
 * One message. The assistant's verified text is plain text (interpolated, never HTML): blank lines separate paragraphs,
 * single new lines (list lines) are kept by CSS (white-space: pre-line).
 * Its cards keep the server's order. Only the list that is active now carries numbers, so an old "2" can never be
 * mistaken for an item of the new list.
 */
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
          @if (isActiveList()) {
            <button type="button" class="msg__store-link" (click)="showInStore()">
              <app-icon name="grid" [size]="16" />
              {{ layout.compact() ? 'הצגת ההמלצות בחנות' : 'מוצגות גם בחנות' }}
            </button>
          }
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
  protected readonly isActiveList = computed(() => this.message().id === this.store.activeListMessageId());
  protected readonly isPreviousList = computed(() => this.message().listUpdate === 'replace' && !this.isActiveList());

  protected showInStore(): void {
    if (this.layout.compact()) this.layout.closeSheet();
    this.scroll.showRecommendations();
  }
}

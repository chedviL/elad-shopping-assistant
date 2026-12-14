import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterNextRender,
  computed,
  effect,
  inject,
  untracked,
  viewChild,
} from '@angular/core';

import { MAX_MESSAGE_LENGTH } from '../core/api/conversation.models';
import { LayoutService } from '../core/layout/layout.service';
import { Icon } from '../shared/icon';
import { ProductImage } from '../shared/product-image';
import { ConversationStore, composeText } from './conversation.store';

const MAX_HEIGHT_PX = 168;
const COUNTER_FROM = MAX_MESSAGE_LENGTH - 300;

/**
 * The message box. Enter sends, Shift+Enter adds a line (and Enter while an IME is composing does nothing). It grows
 * with the text up to a limit. While a reply is on its way the send button becomes "stop" (cancel). The draft lives
 * in the conversation store, so moving around the store never loses it.
 */
@Component({
  selector: 'app-composer',
  imports: [Icon, ProductImage],
  template: `
    <form class="composer" (submit)="$event.preventDefault(); submit()">
      @if (store.productContext(); as ctx) {
        <div class="composer__context">
          <span class="composer__context-thumb"
            ><app-product-image [image]="ctx.image" [fallbackAlt]="ctx.nameHe"
          /></span>
          <span class="composer__context-text">
            <span class="composer__context-label">שאלה על</span>
            <span class="composer__context-name">{{ ctx.nameHe }}</span>
          </span>
          <button
            type="button"
            class="icon-button icon-button--sm"
            aria-label="הסרת המוצר מההודעה"
            data-tip="הסרה"
            (click)="store.productContext.set(null)"
          >
            <app-icon name="x" [size]="16" />
          </button>
        </div>
      }
      <div class="composer__field" [class.is-busy]="store.busy()">
        <label class="visually-hidden" for="advisor-input">הודעה ליועץ הקניות</label>
        <textarea
          #input
          id="advisor-input"
          rows="1"
          [value]="store.draft()"
          [attr.maxlength]="maxLength"
          [placeholder]="placeholder()"
          dir="auto"
          (input)="onInput($event)"
          (keydown)="onKeydown($event)"
          enterkeyhint="send"
          autocomplete="off"
        ></textarea>
        @if (store.busy()) {
          <button
            type="button"
            class="send-button send-button--stop"
            (click)="store.cancel()"
            aria-label="עצירת ההמתנה לתשובה"
            data-tip="עצירה"
          >
            <app-icon name="stop" [size]="16" />
          </button>
        } @else {
          <button
            type="submit"
            class="send-button"
            [class.is-ready]="canSend()"
            [disabled]="!canSend()"
            aria-label="שליחה"
            data-tip="שליחה (Enter)"
          >
            <app-icon name="arrow-up" [size]="18" [stroke]="2.25" />
          </button>
        }
      </div>
      <div class="composer__meta" aria-live="polite">
        @if (tooLong()) {
          <span class="composer__warn">ההודעה ארוכה מדי ({{ length() }}/{{ maxLength }})</span>
        } @else if (length() >= counterFrom) {
          <span>{{ length() }}/{{ maxLength }}</span>
        } @else if (store.busy()) {
          <span class="composer__hint composer__hint--busy"
            >אפשר לעצור את ההמתנה בכל רגע. הטקסט יחזור לתיבה.</span
          >
        } @else {
          <span class="composer__hint"
            ><kbd>Enter</kbd> לשליחה · <kbd>Shift</kbd>+<kbd>Enter</kbd> לשורה חדשה</span
          >
        }
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Composer {
  protected readonly store = inject(ConversationStore);
  private readonly layout = inject(LayoutService);
  private readonly input = viewChild.required<ElementRef<HTMLTextAreaElement>>('input');

  protected readonly maxLength = MAX_MESSAGE_LENGTH;
  protected readonly counterFrom = COUNTER_FROM;
  /** Length of what will actually be sent (with the product reference), against the server's limit. */
  protected readonly length = computed(
    () => composeText(this.store.draft().trim(), this.store.productContext()).length,
  );
  protected readonly tooLong = computed(() => this.length() > MAX_MESSAGE_LENGTH);
  protected readonly canSend = computed(
    () => !!this.store.draft().trim() && !this.tooLong() && !this.store.busy(),
  );
  protected readonly placeholder = computed(() =>
    this.store.productContext()
      ? 'מה תרצו לדעת על המוצר?'
      : this.store.isEmpty()
        ? 'מה אתם מחפשים?'
        : 'אפשר לדייק, לשאול או לחפש משהו אחר',
  );

  constructor() {
    effect(() => {
      if (this.layout.composerFocus() === 0) return;
      untracked(() => setTimeout(() => this.input().nativeElement.focus(), 60));
    });
    // Text placed by a suggestion or given back after a cancel: resize the box to fit it.
    effect(() => {
      this.store.draft();
      untracked(() => queueMicrotask(() => this.resize()));
    });
    afterNextRender(() => this.resize());
  }

  protected onInput(event: Event): void {
    this.store.draft.set((event.target as HTMLTextAreaElement).value);
    this.resize();
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (event.key !== 'Enter' || event.shiftKey || event.isComposing) return;
    event.preventDefault();
    this.submit();
  }

  protected submit(): void {
    if (!this.canSend()) return;
    this.store.send(this.store.draft());
  }

  private resize(): void {
    const el = this.input()?.nativeElement;
    if (!el) return;
    el.style.height = 'auto';
    el.style.height = `${Math.min(el.scrollHeight, MAX_HEIGHT_PX)}px`;
    el.style.overflowY = el.scrollHeight > MAX_HEIGHT_PX ? 'auto' : 'hidden';
  }
}

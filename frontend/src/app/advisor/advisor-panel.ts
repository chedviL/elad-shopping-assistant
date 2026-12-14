import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnDestroy,
  afterNextRender,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';

import { LayoutService } from '../core/layout/layout.service';
import { Icon } from '../shared/icon';
import { AdvisorMessage } from './advisor-message';
import { Composer } from './composer';
import { HistoryView } from './history-view';
import { ConversationStore, FailureReason } from './conversation.store';
import { SUGGESTIONS } from './suggestions';

const FAILURE_TEXT: Record<FailureReason, string> = {
  unknown_outcome:
    'לא התקבלה תשובה. ייתכן שהבקשה עוד טופלה, ולכן ניסיון חוזר לא ייצור הודעה כפולה.',
  unavailable: 'היועץ לא זמין כרגע. אפשר לנסות שוב בעוד רגע.',
  rate_limited: 'נשלחו הרבה הודעות בזמן קצר.',
  busy: 'הודעה קודמת בשיחה הזו עדיין בטיפול, אולי בחלון אחר.',
  invalid: 'לא ניתן לשלוח את ההודעה כפי שהיא. אפשר לערוך אותה ולשלוח שוב.',
  conversation_lost: 'השיחה הקודמת כבר לא זמינה (למשל אחרי ניקוי נתוני הדפדפן).',
  error: 'משהו השתבש בשליחת ההודעה.',
};

/**
 * The shopping advisor: a header with its actions, the conversation (its own scroll area) and the composer pinned at
 * the bottom. On desktop it sits beside the store; on compact screens it is a full sheet. The waiting state is honest:
 * it says the request is being handled and never invents progress steps.
 */
@Component({
  selector: 'app-advisor-panel',
  imports: [Icon, AdvisorMessage, Composer, HistoryView],
  template: `
    <header class="advisor__head">
      <div class="advisor__id">
        <span class="advisor__mark" aria-hidden="true"><span></span></span>
        <div>
          <h2 class="advisor__title" id="advisor-title">{{ view() === 'history' ? 'השיחות שלי' : 'יועץ הקניות' }}</h2>
          <p class="advisor__subtitle">{{ view() === 'history' ? 'השיחות שנשמרו בחשבון שלך' : 'ממליץ מתוך הפריטים שבחנות' }}</p>
        </div>
      </div>
      <div class="advisor__actions">
        @if (view() === 'history') {
          <button type="button" class="icon-button" aria-label="חזרה לשיחה" data-tip="חזרה לשיחה" (click)="showChat()">
            <app-icon name="chat" />
          </button>
        } @else {
          <button type="button" class="icon-button" aria-label="השיחות שלי" data-tip="השיחות שלי" (click)="view.set('history')">
            <app-icon name="history" />
          </button>
          <button
            type="button"
            class="icon-button"
            aria-label="שיחה חדשה"
            data-tip="שיחה חדשה"
            [disabled]="store.isEmpty() && !store.draft()"
            (click)="startNew()"
          >
            <app-icon name="plus" />
          </button>
        }
        @if (layout.compact()) {
          <button
            type="button"
            class="icon-button"
            aria-label="חזרה לחנות"
            data-tip="לחנות"
            (click)="layout.closeSheet()"
          >
            <app-icon name="x" />
          </button>
        } @else {
          <button
            type="button"
            class="icon-button"
            [attr.aria-label]="
              layout.mode() === 'focus' ? 'צמצום רוחב השיחה' : 'הרחבת השיחה לקריאה נוחה'
            "
            [attr.data-tip]="layout.mode() === 'focus' ? 'רוחב רגיל' : 'הרחבה'"
            (click)="layout.setMode(layout.mode() === 'focus' ? 'open' : 'focus')"
          >
            <app-icon [name]="layout.mode() === 'focus' ? 'shrink' : 'expand'" />
          </button>
          <button
            type="button"
            class="icon-button"
            aria-label="מזעור היועץ"
            data-tip="מזעור"
            (click)="layout.setMode('collapsed')"
          >
            <app-icon name="panel-close" />
          </button>
        }
      </div>
    </header>

    @if (view() === 'history') {
      <div class="advisor__body">
        <app-history-view (done)="showChat()" />
      </div>
    }
    <div class="advisor__body" #body [hidden]="view() === 'history'" (scroll)="onScroll()">
      <div class="advisor__log" role="log" aria-labelledby="advisor-title" aria-live="polite">
        @if (store.restoring()) {
          <div class="advisor__restoring" aria-label="טוען את השיחה">
            <div class="skeleton skeleton--bubble"></div>
            <div class="skeleton skeleton--line"></div>
            <div class="skeleton skeleton--line skeleton--short"></div>
          </div>
        } @else if (store.restoreFailed()) {
          <div class="notice" role="alert">
            <app-icon name="alert" [size]="18" />
            <div>
              <p>לא הצלחנו לטעון את השיחה הקודמת.</p>
              <div class="notice__actions">
                <button type="button" class="btn btn--secondary btn--sm" (click)="store.restore()">
                  ניסיון נוסף
                </button>
                <button type="button" class="btn btn--ghost btn--sm" (click)="store.startNew()">
                  שיחה חדשה
                </button>
              </div>
            </div>
          </div>
        } @else if (store.isEmpty()) {
          <div class="advisor-empty">
            <span class="advisor-empty__mark" aria-hidden="true"><span></span></span>
            <p class="advisor-empty__title">מה מתאים לך היום?</p>
            <p class="advisor-empty__text">
              אפשר לבקש בשפה חופשית: מידה, צבע, תקציב, אירוע או סתם תחושה. אחפש בין הפריטים שבחנות
              ואסביר למה כל אחד מתאים.
            </p>
            <p class="advisor-empty__label" id="suggestions-label">אפשר להתחיל מכאן</p>
            <ul class="suggestions" aria-labelledby="suggestions-label">
              @for (s of suggestions; track s.text; let i = $index) {
                <li class="suggestions__item" [style.--i]="i">
                  <button type="button" class="suggestion" (click)="useSuggestion(s.text)">
                    <span class="suggestion__icon" aria-hidden="true"
                      ><app-icon [name]="s.icon" [size]="16"
                    /></span>
                    <span class="suggestion__body">
                      <span class="suggestion__label">{{ s.label }}</span>
                      <span class="suggestion__text">{{ s.text }}</span>
                    </span>
                  </button>
                </li>
              }
            </ul>
          </div>
        }

        @for (m of store.messages(); track m.id) {
          <app-advisor-message class="enter-msg" [message]="m" [attr.data-message-id]="m.id" />
        }

        @if (store.outgoing(); as out) {
          <div
            class="msg msg--user enter-msg"
            [class.is-failed]="out.status === 'failed'"
            data-outgoing
          >
            <p class="msg__bubble">{{ out.text }}</p>
          </div>
          @if (out.status === 'sending') {
            <div class="thinking enter-msg" role="status">
              <span class="thinking__mark" aria-hidden="true"><span></span></span>
              <span class="thinking__body">
                @for (t of [waitingText()]; track t) {
                  <span class="thinking__text">{{ t }}</span>
                }
                @if (showBrowseHint()) {
                  <span class="thinking__hint"
                    >אפשר להמשיך לגלוש בחנות בינתיים. התשובה תחכה כאן.</span
                  >
                }
              </span>
            </div>
          } @else if (store.failure(); as f) {
            <div class="notice notice--error enter-msg" role="alert">
              <app-icon name="alert" [size]="18" />
              <div>
                <p>
                  {{ failureText(f.reason) }}
                  @if (f.reason === 'rate_limited' && secondsLeft() > 0) {
                    אפשר לנסות שוב בעוד {{ secondsLeft() }} שניות.
                  }
                </p>
                <div class="notice__actions">
                  @if (f.reason === 'conversation_lost') {
                    <button type="button" class="btn btn--primary btn--sm" (click)="store.retry()">
                      שליחה בשיחה חדשה
                    </button>
                  } @else if (f.reason !== 'invalid') {
                    <button
                      type="button"
                      class="btn btn--secondary btn--sm"
                      [disabled]="secondsLeft() > 0"
                      (click)="store.retry()"
                    >
                      <app-icon name="retry" [size]="16" />
                      ניסיון נוסף
                    </button>
                  }
                  <button
                    type="button"
                    class="btn btn--ghost btn--sm"
                    (click)="store.discardFailed()"
                  >
                    עריכת ההודעה
                  </button>
                </div>
                @if (f.correlationId) {
                  <p class="notice__ref">
                    מזהה לפנייה לתמיכה: <span dir="ltr">{{ f.correlationId }}</span>
                  </p>
                }
              </div>
            </div>
          }
        }
      </div>
      <div class="advisor__jump-dock">
        @if (jump(); as j) {
          <button
            type="button"
            class="advisor__jump"
            [class.advisor__jump--new]="j === 'reply'"
            (click)="jumpToLatest()"
            [attr.aria-label]="j === 'reply' ? 'מעבר לתשובה החדשה' : 'מעבר לסוף השיחה'"
          >
            @if (j === 'reply') {
              <span>תשובה חדשה</span>
            }
            <app-icon name="arrow-down" [size]="16" />
          </button>
        }
      </div>
    </div>

    @if (view() === 'chat') {
      <app-composer />
    }
  `,
  host: { class: 'advisor', role: 'complementary', 'aria-labelledby': 'advisor-title' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AdvisorPanel implements OnDestroy {
  protected readonly store = inject(ConversationStore);
  protected readonly layout = inject(LayoutService);
  private readonly body = viewChild.required<ElementRef<HTMLElement>>('body');
  protected readonly suggestions = SUGGESTIONS;
  /** The conversation, or "my conversations" in the same panel. */
  protected readonly view = signal<'chat' | 'history'>('chat');

  private readonly now = signal(Date.now());
  private readonly ticker = setInterval(() => this.now.set(Date.now()), 1000);

  protected readonly waitingText = computed(() => {
    const out = this.store.outgoing();
    const elapsed = out ? this.now() - out.startedAt : 0;
    if (elapsed < 2500) return 'רק רגע…';
    if (elapsed < 9000) return 'מחפש עבורך…';
    if (elapsed < 18000) return 'מחפש אפשרויות שמתאימות לבקשה שלך…';
    return 'הבקשה עדיין בטיפול, עוד מעט…';
  });

  /** Honest help for a long wait: the store stays usable while the advisor works. */
  protected readonly showBrowseHint = computed(() => {
    const out = this.store.outgoing();
    return !!out && out.status === 'sending' && this.now() - out.startedAt > 4500;
  });

  protected readonly secondsLeft = computed(() => {
    const retryAt = this.store.failure()?.retryAt;
    return retryAt ? Math.max(Math.ceil((retryAt - this.now()) / 1000), 0) : 0;
  });

  /** The conversation is scrolled to (near) its end: new content may follow it there. */
  private readonly nearBottom = signal(true);
  /** A reply arrived while the customer was reading higher up: offered, never forced. */
  private readonly unseenReply = signal<string | null>(null);
  protected readonly jump = computed<'reply' | 'down' | null>(() => {
    if (this.unseenReply()) return 'reply';
    return !this.nearBottom() && this.store.messages().length > 0 ? 'down' : null;
  });
  /** Until this time the scroll events are ours (a smooth scroll in progress), not the customer's. */
  private autoScrollUntil = 0;
  private resizeObserver: ResizeObserver | null = null;

  constructor() {
    // A new message of the customer (their own action): show it and the waiting state at the bottom.
    effect(() => {
      if (!this.store.outgoing()) return;
      untracked(() => {
        this.unseenReply.set(null);
        requestAnimationFrame(() => this.scrollToBottom());
      });
    });
    // A reply arrived: bring the start of the turn into view, so a long answer is read from its beginning. If the
    // customer scrolled up to read meanwhile, keep their place and offer the reply instead.
    let count = this.store.messages().length;
    effect(() => {
      const messages = this.store.messages();
      const added = messages.length - count;
      count = messages.length;
      if (added <= 0) return;
      const last = messages[messages.length - 1];
      const turnStart = last.role === 'assistant' ? messages[messages.length - 2]?.id : last.id;
      untracked(() => {
        if (added > 2) {
          // A whole conversation was loaded (reload, another conversation): open it at its latest turn, at once.
          requestAnimationFrame(() => this.revealTurn(turnStart, false));
        } else if (this.nearBottom()) {
          requestAnimationFrame(() => this.revealTurn(turnStart, true));
        } else {
          this.unseenReply.set(turnStart ?? null);
        }
      });
    });
    // The advisor changed width (expand, shrink, window resize): a reader at the end stays at the end. Elsewhere the
    // browser's scroll anchoring keeps the paragraph being read in place.
    afterNextRender(() => {
      if (typeof ResizeObserver === 'undefined') return;
      const el = this.body().nativeElement;
      this.resizeObserver = new ResizeObserver(() => {
        if (this.nearBottom() && !this.unseenReply()) el.scrollTop = el.scrollHeight;
      });
      this.resizeObserver.observe(el);
    });
  }

  ngOnDestroy(): void {
    clearInterval(this.ticker);
    this.resizeObserver?.disconnect();
  }

  protected onScroll(): void {
    const el = this.body().nativeElement;
    const near = el.scrollHeight - el.scrollTop - el.clientHeight < 96;
    if (Date.now() < this.autoScrollUntil && !near) return;
    this.nearBottom.set(near);
    if (near) this.unseenReply.set(null);
  }

  protected jumpToLatest(): void {
    const reply = this.unseenReply();
    this.unseenReply.set(null);
    if (reply) this.revealTurn(reply, true);
    else this.scrollToBottom();
  }

  protected useSuggestion(text: string): void {
    this.store.draft.set(text);
    this.layout.composerFocus.update((n) => n + 1);
  }

  protected showChat(): void {
    this.view.set('chat');
    this.layout.composerFocus.update((n) => n + 1);
  }

  protected startNew(): void {
    this.store.startNew();
    this.unseenReply.set(null);
    this.nearBottom.set(true);
    this.layout.composerFocus.update((n) => n + 1);
  }

  protected failureText(reason: FailureReason): string {
    return FAILURE_TEXT[reason];
  }

  private scrollToBottom(): void {
    const el = this.body().nativeElement;
    this.autoScroll(el, el.scrollHeight, true);
    this.nearBottom.set(true);
  }

  private revealTurn(messageId: string | undefined, smooth: boolean): void {
    const el = this.body().nativeElement;
    const target = messageId
      ? el.querySelector<HTMLElement>(`[data-message-id="${messageId}"]`)
      : null;
    if (!target) return this.scrollToBottom();
    const top =
      target.getBoundingClientRect().top - el.getBoundingClientRect().top + el.scrollTop - 12;
    this.autoScroll(el, top, smooth);
  }

  private autoScroll(el: HTMLElement, top: number, smooth: boolean): void {
    this.autoScrollUntil = Date.now() + 700;
    scrollElement(el, top, smooth);
  }
}

/** Smooth unless the customer prefers reduced motion; plain scrollTop where scrollTo is missing. */
function scrollElement(el: HTMLElement, top: number, smooth: boolean): void {
  if (typeof el.scrollTo === 'function')
    el.scrollTo({ top, behavior: smooth && !reducedMotion() ? 'smooth' : 'auto' });
  else el.scrollTop = top;
}

function reducedMotion(): boolean {
  return (
    typeof window !== 'undefined' &&
    !!window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
  );
}

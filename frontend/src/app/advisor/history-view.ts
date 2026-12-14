import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';

import { Icon } from '../shared/icon';
import { ConversationStore } from './conversation.store';
import { HistoryStore } from './history.store';

const DATE = new Intl.DateTimeFormat('he-IL', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });

export const DELETE_ONE_TEXT = 'האם למחוק את השיחה? לא ניתן לשחזר אותה לאחר המחיקה.';
export const DELETE_ALL_TEXT = 'פעולה זו תמחק את כל השיחות בחשבון הנוכחי. לא ניתן לבטל אותה.';

/**
 * "My conversations", a view inside the advisor panel (no third panel): the signed-in user's own conversations, newest
 * activity first. Opening one restores it in the advisor; deleting asks first and is final.
 */
@Component({
  selector: 'app-history-view',
  imports: [Icon],
  template: `
    <div class="history">
      <div class="history__bar">
        <button type="button" class="btn btn--primary btn--sm" (click)="startNew()">
          <app-icon name="plus" [size]="16" />
          שיחה חדשה
        </button>
      </div>

      @if (history.deleteError()) {
        <p class="notice notice--error" role="alert"><app-icon name="alert" [size]="18" />המחיקה לא הצליחה. אפשר לנסות שוב.</p>
      }

      @if (history.loading() && !history.items().length) {
        <div class="history__loading" aria-label="טוען את השיחות">
          <div class="skeleton skeleton--line"></div>
          <div class="skeleton skeleton--line"></div>
          <div class="skeleton skeleton--line skeleton--short"></div>
        </div>
      } @else if (history.error() && !history.items().length) {
        <div class="notice notice--error" role="alert">
          <app-icon name="alert" [size]="18" />
          <div>
            <p>לא הצלחנו לטעון את השיחות.</p>
            <div class="notice__actions">
              <button type="button" class="btn btn--secondary btn--sm" (click)="history.load()">ניסיון נוסף</button>
            </div>
          </div>
        </div>
      } @else if (history.loaded() && !history.items().length) {
        <div class="history__empty">
          <span class="history__empty-icon" aria-hidden="true"><app-icon name="history" [size]="22" /></span>
          <p>עדיין אין שיחות שמורות. שיחה חדשה תופיע כאן אחרי ההודעה הראשונה.</p>
        </div>
      } @else {
        <ul class="history__list" aria-label="השיחות שלי">
          @for (item of history.items(); track item.id) {
            <li class="history__item" [class.is-active]="item.id === conversation.conversationId()">
              @if (confirming() === item.id) {
                <div class="history__confirm" role="alertdialog" aria-modal="false" [attr.aria-labelledby]="'confirm-' + item.id">
                  <p [id]="'confirm-' + item.id">{{ deleteOneText }}</p>
                  <div class="notice__actions">
                    <button type="button" class="btn btn--primary btn--sm history__danger" [disabled]="!!history.deleting()" (click)="remove(item.id)">
                      {{ history.deleting() === item.id ? 'מוחק…' : 'מחיקה' }}
                    </button>
                    <button type="button" class="btn btn--ghost btn--sm" (click)="confirming.set(null)">ביטול</button>
                  </div>
                </div>
              } @else {
                <button
                  type="button"
                  class="history__open"
                  [attr.aria-current]="item.id === conversation.conversationId() ? 'true' : null"
                  (click)="open(item.id)"
                >
                  <span class="history__title">{{ item.title || 'שיחה ללא כותרת' }}</span>
                  <span class="history__meta">
                    {{ format(item.updatedAt) }}
                    @if (item.id === conversation.conversationId()) {
                      · השיחה הפעילה
                    }
                  </span>
                </button>
                <button
                  type="button"
                  class="icon-button icon-button--sm"
                  [attr.aria-label]="'מחיקת השיחה ' + (item.title || '')"
                  [disabled]="!!history.deleting()"
                  (click)="confirming.set(item.id)"
                >
                  <app-icon name="trash" [size]="16" />
                </button>
              }
            </li>
          }
        </ul>
        @if (history.nextCursor()) {
          <button type="button" class="btn btn--ghost btn--sm btn--block" [disabled]="history.loading()" (click)="history.loadMore()">
            {{ history.loading() ? 'טוען…' : 'הצגת שיחות נוספות' }}
          </button>
        }
        @if (history.error() && history.items().length) {
          <p class="notice notice--error" role="alert"><app-icon name="alert" [size]="18" />לא הצלחנו לטעון שיחות נוספות.</p>
        }
      }

      @if (history.items().length) {
        <div class="history__footer">
          @if (confirming() === '*') {
            <div class="history__confirm" role="alertdialog" aria-modal="false" aria-labelledby="confirm-all">
              <p id="confirm-all">{{ deleteAllText }}</p>
              <div class="notice__actions">
                <button type="button" class="btn btn--primary btn--sm history__danger" [disabled]="!!history.deleting()" (click)="removeAll()">
                  {{ history.deleting() === '*' ? 'מוחק…' : 'מחיקת כל השיחות' }}
                </button>
                <button type="button" class="btn btn--ghost btn--sm" (click)="confirming.set(null)">ביטול</button>
              </div>
            </div>
          } @else {
            <button type="button" class="btn btn--ghost btn--sm history__danger-text" [disabled]="!!history.deleting()" (click)="confirming.set('*')">
              <app-icon name="trash" [size]="16" />
              מחיקת כל השיחות שלי
            </button>
          }
        </div>
      }
    </div>
  `,
  styles: `
    :host {
      display: block;
    }
    .history {
      display: grid;
      gap: 14px;
      padding: 16px;
    }
    .history__bar {
      display: flex;
    }
    .history__loading {
      display: grid;
      gap: 10px;
    }
    .history__empty {
      display: grid;
      justify-items: center;
      gap: 10px;
      padding: 28px 12px;
      text-align: center;
      color: var(--text-2);
    }
    .history__empty p {
      margin: 0;
      max-width: 30ch;
    }
    .history__empty-icon {
      display: grid;
      place-items: center;
      width: 44px;
      height: 44px;
      border-radius: 50%;
      background: var(--brand-soft);
      color: var(--brand);
    }
    .history__list {
      list-style: none;
      margin: 0;
      padding: 0;
      display: grid;
      gap: 4px;
    }
    .history__item {
      display: flex;
      align-items: center;
      gap: 6px;
      border-radius: var(--r-control);
      padding: 2px 4px;
    }
    .history__item.is-active {
      background: var(--selected);
    }
    .history__open {
      flex: 1;
      min-width: 0;
      display: grid;
      gap: 2px;
      text-align: start;
      background: none;
      border: 0;
      padding: 8px 6px;
      font: inherit;
      color: inherit;
      cursor: pointer;
      border-radius: var(--r-control);
    }
    .history__open:hover {
      background: var(--hover);
    }
    .history__open:focus-visible {
      outline: none;
      box-shadow: var(--focus-ring);
    }
    .history__title {
      font-weight: 500;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .history__meta {
      color: var(--text-2);
      font-size: 0.8125rem;
    }
    .history__confirm {
      flex: 1;
      padding: 10px;
      background: var(--error-soft);
      border: 1px solid var(--error-border);
      border-radius: var(--r-control);
    }
    .history__confirm p {
      margin: 0 0 8px;
    }
    .history__danger {
      background: var(--error);
      border-color: var(--error);
    }
    .history__danger-text {
      color: var(--error);
    }
    .history__footer {
      border-top: 1px solid var(--border);
      padding-top: 12px;
      display: flex;
    }
    .notice {
      margin: 0;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HistoryView {
  protected readonly history = inject(HistoryStore);
  protected readonly conversation = inject(ConversationStore);
  /** Asks the panel to show the conversation (after opening one or starting a new one). */
  readonly done = output<void>();

  /** The id waiting for confirmation ('*' = all). */
  protected readonly confirming = signal<string | null>(null);
  protected readonly deleteOneText = DELETE_ONE_TEXT;
  protected readonly deleteAllText = DELETE_ALL_TEXT;

  constructor() {
    this.history.load(); // fresh on every opening: a new conversation's first turn shows up here
  }

  protected format(iso: string): string {
    return DATE.format(new Date(iso));
  }

  protected open(id: string): void {
    this.conversation.open(id);
    this.done.emit();
  }

  protected startNew(): void {
    this.conversation.startNew();
    this.done.emit();
  }

  protected remove(id: string): void {
    this.history.remove(id);
    this.confirming.set(null);
  }

  protected removeAll(): void {
    this.history.removeAll();
    this.confirming.set(null);
  }
}

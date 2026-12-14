import { Injectable, inject, signal } from '@angular/core';
import { Subscription } from 'rxjs';

import { ApiFailure, toApiFailure } from '../core/api/api-error';
import { ConversationApi } from '../core/api/conversation-api';
import { ConversationSummary } from '../core/api/conversation.models';
import { SessionScoped } from '../core/auth/session-reset';
import { ConversationStore } from './conversation.store';

const PAGE_SIZE = 20;

/**
 * "My conversations": the signed-in user's history, read from the server page by page (titles and dates only, never
 * the messages). Deleting is done on the server first; the list changes only after it confirmed. Everything is
 * dropped when the user changes.
 */
@Injectable({ providedIn: 'root' })
export class HistoryStore implements SessionScoped {
  private readonly api = inject(ConversationApi);
  private readonly conversation = inject(ConversationStore);

  readonly items = signal<ConversationSummary[]>([]);
  readonly loading = signal(false);
  readonly loaded = signal(false);
  readonly error = signal<ApiFailure | null>(null);
  readonly nextCursor = signal<string | null>(null);
  /** The id being deleted ('*' = all), to disable the buttons meanwhile. */
  readonly deleting = signal<string | null>(null);
  readonly deleteError = signal<ApiFailure | null>(null);

  private epoch = 0;
  private request: Subscription | null = null;

  /** Reloads the first page (on opening the history, after a new conversation got its first turn). */
  load(): void {
    this.fetch(null);
  }

  loadMore(): void {
    const cursor = this.nextCursor();
    if (cursor && !this.loading()) this.fetch(cursor);
  }

  remove(id: string): void {
    if (this.deleting()) return;
    const epoch = this.epoch;
    this.deleting.set(id);
    this.deleteError.set(null);
    this.api.delete(id).subscribe({
      next: () => this.removed(epoch, id),
      error: (error: unknown) => {
        if (epoch !== this.epoch) return;
        const failure = toApiFailure(error);
        if (failure.status === 404) this.removed(epoch, id); // already gone (another tab): same outcome
        else {
          this.deleting.set(null);
          this.deleteError.set(failure);
        }
      },
    });
  }

  removeAll(): void {
    if (this.deleting()) return;
    const epoch = this.epoch;
    this.deleting.set('*');
    this.deleteError.set(null);
    this.api.deleteAll().subscribe({
      next: () => {
        if (epoch !== this.epoch) return;
        this.deleting.set(null);
        this.items.set([]);
        this.nextCursor.set(null);
        this.conversation.forgetDeleted(null);
      },
      error: (error: unknown) => {
        if (epoch !== this.epoch) return;
        this.deleting.set(null);
        this.deleteError.set(toApiFailure(error));
      },
    });
  }

  resetForUser(): void {
    this.epoch++;
    this.request?.unsubscribe();
    this.request = null;
    this.items.set([]);
    this.loading.set(false);
    this.loaded.set(false);
    this.error.set(null);
    this.nextCursor.set(null);
    this.deleting.set(null);
    this.deleteError.set(null);
  }

  private removed(epoch: number, id: string): void {
    if (epoch !== this.epoch) return;
    this.deleting.set(null);
    this.items.update((list) => list.filter((item) => item.id !== id));
    this.conversation.forgetDeleted(id);
  }

  private fetch(cursor: string | null): void {
    const epoch = this.epoch;
    this.request?.unsubscribe();
    this.loading.set(true);
    this.error.set(null);
    this.request = this.api.list(cursor, PAGE_SIZE).subscribe({
      next: (page) => {
        if (epoch !== this.epoch) return;
        this.items.update((list) => (cursor ? [...list, ...page.items.filter((i) => !list.some((l) => l.id === i.id))] : page.items));
        this.nextCursor.set(page.nextCursor);
        this.loading.set(false);
        this.loaded.set(true);
      },
      error: (error: unknown) => {
        if (epoch !== this.epoch) return;
        this.loading.set(false);
        this.error.set(toApiFailure(error));
      },
    });
  }
}

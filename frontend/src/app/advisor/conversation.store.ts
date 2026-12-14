import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, Subscription, map, of, switchMap, tap } from 'rxjs';

import { ApiFailure, toApiFailure } from '../core/api/api-error';
import { SessionScoped } from '../core/auth/session-reset';
import { ImageRef } from '../core/api/catalog.models';
import { ConversationApi } from '../core/api/conversation-api';
import { Conversation, MAX_MESSAGE_LENGTH, Message, ProductCard, Turn } from '../core/api/conversation.models';

/** Per signed-in user: "forma.conversationId:<email>" (an id only; it grants nothing — the server checks the owner). */
const STORAGE_KEY = 'forma.conversationId';
const BUSY_RETRY_DELAY_MS = 2500;
const BUSY_RETRY_LIMIT = 8;
const IMAGE_REFRESH_INTERVAL_MS = 60_000;
/** Longer than the whole reveal (at most ~600ms), so the mark is gone before anything could re-render the message. */
const REVEAL_CLEAR_MS = 1500;

/** A product the customer chose in the store to ask about. Only names travel: the server reads all facts itself. */
export interface ProductContext {
  productId: string;
  slug: string;
  nameHe: string;
  variantId: string | null;
  colorName: string | null;
  sizeLabel: string | null;
  image: ImageRef | null;
}

/** The customer's message that is being answered now, or that failed and can be retried. */
export interface OutgoingMessage {
  clientMessageId: string;
  /** Exactly what is sent to the server. */
  text: string;
  /** What the customer typed, and the product chip, to give back to the composer on cancel or edit. */
  draft: string;
  context: ProductContext | null;
  status: 'sending' | 'failed';
  startedAt: number;
}

export type FailureReason =
  | 'unknown_outcome' // no answer: the server may or may not have saved the turn → retry with the same id
  | 'unavailable' // 503: nothing was saved
  | 'rate_limited'
  | 'busy' // another message of this conversation is being answered (e.g. another tab)
  | 'invalid'
  | 'conversation_lost'
  | 'error';

export interface TurnFailure {
  reason: FailureReason;
  correlationId: string | null;
  /** Epoch ms before which a retry is pointless (429 Retry-After). */
  retryAt: number | null;
}

export interface ActiveList {
  messageId: string;
  products: ProductCard[];
  /** The customer's request that produced the list (the message before the reply). */
  requestText: string | null;
}

/** The latest reply ended a search without products the store can show (not an error). */
export interface SearchOutcome {
  messageId: string;
  status: 'no_matches' | 'insufficient_evidence' | 'incomplete_search';
}

/**
 * The conversation as the browser sees it. The server is the source of truth for messages, cards and the active list;
 * this store only shows them, keeps one turn in flight, and makes retries idempotent (same clientMessageId).
 * It never parses the customer's or the assistant's text to decide anything.
 */
@Injectable({ providedIn: 'root' })
export class ConversationStore implements SessionScoped {
  private readonly api = inject(ConversationApi);
  private storageKey = STORAGE_KEY;
  /** Bumped on every reset: an answer that belongs to an earlier user or conversation is dropped on arrival. */
  private epoch = 0;

  readonly conversationId = signal<string | null>(readStoredId(STORAGE_KEY));
  readonly messages = signal<Message[]>([]);
  readonly activeListMessageId = signal<string | null>(null);
  readonly outgoing = signal<OutgoingMessage | null>(null);
  readonly failure = signal<TurnFailure | null>(null);
  readonly restoring = signal(false);
  readonly restoreFailed = signal<ApiFailure | null>(null);
  readonly draft = signal('');
  readonly productContext = signal<ProductContext | null>(null);
  /** Increments every time a reply replaced the active list (the store reacts to it, not to every message). */
  readonly listVersion = signal(0);
  /**
   * The reply that just arrived in this tab: only it is revealed block by block (a client-side effect on a reply that
   * is already complete and verified). History, a reload or a restored conversation always shows at once.
   */
  readonly revealMessageId = signal<string | null>(null);

  readonly busy = computed(() => this.outgoing()?.status === 'sending');
  readonly isEmpty = computed(() => this.messages().length === 0 && this.outgoing() === null);

  readonly activeList = computed<ActiveList | null>(() => {
    const id = this.activeListMessageId();
    const messages = this.messages();
    const index = messages.findIndex((m) => m.id === id);
    if (index < 0 || messages[index].products.length === 0) return null;
    const request = [...messages.slice(0, index)].reverse().find((m) => m.role === 'user');
    return { messageId: messages[index].id, products: messages[index].products, requestText: request?.text ?? null };
  });

  readonly latestOutcome = computed<SearchOutcome | null>(() => {
    const last = [...this.messages()].reverse().find((m) => m.role === 'assistant');
    if (!last || last.listUpdate === 'replace' || last.products.length > 0) return null;
    const status = last.resultStatus;
    return status === 'no_matches' || status === 'insufficient_evidence' || status === 'incomplete_search'
      ? { messageId: last.id, status }
      : null;
  });

  private inFlight: Subscription | null = null;
  private restoreSub: Subscription | null = null;
  private retryTimer: ReturnType<typeof setTimeout> | null = null;
  /** After a cancel or an unclear failure: sending the same text again reuses its id, so no turn is ever doubled. */
  private reusable: { text: string; clientMessageId: string } | null = null;
  private lastImageRefresh = 0;
  private revealTimer: ReturnType<typeof setTimeout> | null = null;

  /** Reads the saved conversation (after a reload). A conversation the server does not know is dropped quietly. */
  restore(): void {
    const id = this.conversationId();
    if (!id || this.restoring()) return;
    this.reveal(null);
    this.restoring.set(true);
    this.restoreFailed.set(null);
    const epoch = this.epoch;
    this.restoreSub = this.api.get(id).subscribe({
      next: (conversation) => {
        if (epoch !== this.epoch) return;
        this.restoring.set(false);
        if (conversation.id === this.conversationId()) this.applyConversation(conversation);
      },
      error: (error: unknown) => {
        if (epoch !== this.epoch) return;
        this.restoring.set(false);
        const failure = toApiFailure(error);
        if (failure.status === 404) this.forget();
        else this.restoreFailed.set(failure);
      },
    });
  }

  /** Re-reads the conversation (fresh signed image URLs, or to learn whether an unclear turn was saved). */
  refresh(): void {
    const id = this.conversationId();
    if (!id) return;
    const epoch = this.epoch;
    this.api.get(id).subscribe({
      next: (conversation) => {
        if (epoch === this.epoch && conversation.id === this.conversationId()) this.applyConversation(conversation);
      },
      error: (error: unknown) => {
        if (epoch === this.epoch && toApiFailure(error).status === 404 && !this.busy()) this.loseConversation();
      },
    });
  }

  /** A card image failed to load: its signed URL probably expired. At most one refresh a minute. */
  imageExpired(): void {
    const now = Date.now();
    if (now - this.lastImageRefresh < IMAGE_REFRESH_INTERVAL_MS) return;
    this.lastImageRefresh = now;
    this.refresh();
  }

  /** Sends the composer's text. Returns false when nothing was sent (empty, too long, or a turn is in flight). */
  send(rawText: string): boolean {
    if (this.busy()) return false;
    const draft = rawText.trim();
    if (!draft) return false;
    const context = this.productContext();
    const text = composeText(draft, context);
    if (text.length > MAX_MESSAGE_LENGTH) return false;

    const clientMessageId = this.reusable?.text === text ? this.reusable.clientMessageId : newClientMessageId();
    this.reusable = null;
    this.failure.set(null);
    this.draft.set('');
    this.productContext.set(null);
    const outgoing: OutgoingMessage = { clientMessageId, text, draft, context, status: 'sending', startedAt: Date.now() };
    this.outgoing.set(outgoing);
    this.dispatch(outgoing, 0);
    return true;
  }

  /** Retries the failed message with the SAME clientMessageId: the server returns the saved turn if there is one. */
  retry(): void {
    const outgoing = this.outgoing();
    const failure = this.failure();
    if (!outgoing || outgoing.status !== 'failed' || !failure) return;
    if (failure.retryAt !== null && Date.now() < failure.retryAt) return;

    if (failure.reason === 'conversation_lost') {
      // The old conversation is gone: the same words start a new conversation, as a new turn.
      const { draft, context } = outgoing;
      this.startNew();
      this.productContext.set(context);
      this.send(draft);
      return;
    }
    const again: OutgoingMessage = { ...outgoing, status: 'sending', startedAt: Date.now() };
    this.failure.set(null);
    this.outgoing.set(again);
    if (failure.reason === 'busy') this.refresh();
    this.dispatch(again, 0);
  }

  /** Stops waiting. Nothing is shown as an error; the text goes back to the composer for another try. */
  cancel(): void {
    const outgoing = this.outgoing();
    if (!outgoing || outgoing.status !== 'sending') return;
    this.stopInFlight();
    this.outgoing.set(null);
    this.giveBack(outgoing);
    // The server normally keeps nothing for a cancelled turn, but the answer may have been saved just before.
    setTimeout(() => this.refresh(), 1500);
  }

  /** Takes the failed message back into the composer (to edit it or send it later). */
  discardFailed(): void {
    const outgoing = this.outgoing();
    const failure = this.failure();
    if (!outgoing || outgoing.status !== 'failed') return;
    this.outgoing.set(null);
    this.failure.set(null);
    this.giveBack(outgoing);
    if (failure?.reason === 'unknown_outcome') this.refresh();
  }

  /** Resends the customer's message that preceded a technical-error reply. It is a new turn (new id). */
  resendAfterTechnicalError(assistantMessageId: string): void {
    const messages = this.messages();
    const index = messages.findIndex((m) => m.id === assistantMessageId);
    const request = [...messages.slice(0, Math.max(index, 0))].reverse().find((m) => m.role === 'user');
    if (request) this.send(request.text);
  }

  /** Opens one of the user's earlier conversations from the history (messages, context and active list from the server). */
  open(id: string): void {
    if (id === this.conversationId() && !this.restoreFailed()) return;
    this.startNew();
    this.remember(id);
    this.restore();
  }

  /** The server deleted this conversation (one, or all of them): if it is the open one, start clean. */
  forgetDeleted(id: string | null): void {
    if (id === null || id === this.conversationId()) this.startNew();
  }

  /**
   * Sign-out, an expired session or another account: drop everything of the previous user (in memory and its saved id),
   * then read this user's own last conversation id. The id grants nothing (the server checks the owner); the per-user
   * key only keeps one user's id from being opened for another. A fresh sign-in (the demo accounts are shared) opens a
   * clean advisor: the saved id is dropped, so neither the sign-in nor a reload after it reopens an earlier conversation
   * (it stays on the server, one click away in the history). A reload of a running session keeps its conversation.
   */
  resetForUser(email: string | null, freshSignIn = false): void {
    this.startNew();
    removeStored(STORAGE_KEY); // the Phase 5 key (anonymous era)
    this.storageKey = email ? `${STORAGE_KEY}:${email.toLowerCase()}` : STORAGE_KEY;
    if (email && freshSignIn) removeStored(this.storageKey);
    this.conversationId.set(email ? readStoredId(this.storageKey) : null);
  }

  /** A clean start: new context, no recommendations. The server conversation is created on the first message. */
  startNew(): void {
    this.epoch++;
    this.restoreSub?.unsubscribe();
    this.restoreSub = null;
    this.restoring.set(false);
    this.stopInFlight();
    this.reveal(null);
    this.forget();
    this.messages.set([]);
    this.activeListMessageId.set(null);
    this.outgoing.set(null);
    this.failure.set(null);
    this.restoreFailed.set(null);
    this.productContext.set(null);
    this.draft.set('');
    this.reusable = null;
  }

  askAbout(context: ProductContext): void {
    this.productContext.set(context);
  }

  private dispatch(outgoing: OutgoingMessage, attempt: number): void {
    this.stopInFlight();
    const epoch = this.epoch;
    const id = this.conversationId();
    const conversationId$: Observable<string> = id
      ? of(id)
      : this.api.create().pipe(
          tap((created) => {
            if (epoch === this.epoch) this.remember(created.id);
          }),
          map((created) => created.id),
        );
    this.inFlight = conversationId$
      .pipe(switchMap((cid) => this.api.send(cid, { clientMessageId: outgoing.clientMessageId, text: outgoing.text })))
      .subscribe({
        next: (turn) => {
          if (epoch === this.epoch) this.accept(turn);
        },
        error: (error: unknown) => {
          if (epoch === this.epoch) this.fail(outgoing, toApiFailure(error), attempt);
        },
      });
  }

  private accept(turn: Turn): void {
    this.inFlight = null;
    if (turn.conversationId !== this.conversationId()) return; // a reply for a conversation the customer left
    const ids = new Set([turn.userMessage.id, turn.assistantMessage.id]);
    this.messages.update((list) => [...list.filter((m) => !ids.has(m.id)), turn.userMessage, turn.assistantMessage]);
    this.activeListMessageId.set(turn.activeListMessageId);
    this.outgoing.set(null);
    this.failure.set(null);
    if (turn.assistantMessage.listUpdate === 'replace') this.listVersion.update((v) => v + 1);
    this.reveal(turn.assistantMessage.id);
  }

  /** Marks the new reply for the reveal, then clears the mark so a re-rendered message never animates again. */
  private reveal(messageId: string | null): void {
    if (this.revealTimer) clearTimeout(this.revealTimer);
    this.revealTimer = null;
    this.revealMessageId.set(messageId);
    if (messageId) this.revealTimer = setTimeout(() => this.reveal(null), REVEAL_CLEAR_MS);
  }

  private fail(outgoing: OutgoingMessage, failure: ApiFailure, attempt: number): void {
    this.inFlight = null;
    // The same message is still being answered (e.g. a retry right after a lost connection): wait for it.
    if (failure.code === 'turn_in_progress' && attempt < BUSY_RETRY_LIMIT) {
      this.retryTimer = setTimeout(() => this.dispatch(outgoing, attempt + 1), BUSY_RETRY_DELAY_MS);
      return;
    }
    // The conversation moved on while this turn was answered: sending the same id again is safe.
    if (failure.code === 'turn_expired' && attempt < 1) {
      this.dispatch(outgoing, attempt + 1);
      return;
    }

    let reason: FailureReason;
    if (failure.status === 404) reason = 'conversation_lost';
    else if (failure.status === 429) reason = 'rate_limited';
    else if (failure.code === 'conversation_busy' || failure.code === 'turn_in_progress') reason = 'busy';
    else if (failure.status === 400) reason = 'invalid';
    else if (failure.status === 503) reason = 'unavailable';
    else if (failure.outcomeUnknown) reason = 'unknown_outcome';
    else reason = 'error';

    if (reason === 'conversation_lost') this.forget();
    const retryAt = reason === 'rate_limited' ? Date.now() + (failure.retryAfterSeconds ?? 10) * 1000 : null;
    this.outgoing.set({ ...outgoing, status: 'failed' });
    this.failure.set({ reason, correlationId: failure.correlationId, retryAt });
  }

  private applyConversation(conversation: Conversation): void {
    this.reveal(null);
    this.messages.set(conversation.messages);
    const before = this.activeListMessageId();
    this.activeListMessageId.set(conversation.activeListMessageId);
    if (before !== null && before !== conversation.activeListMessageId && conversation.activeListMessageId !== null) {
      this.listVersion.update((v) => v + 1);
    }
  }

  private giveBack(outgoing: OutgoingMessage): void {
    this.draft.set(outgoing.draft);
    this.productContext.set(outgoing.context);
    this.reusable = { text: outgoing.text, clientMessageId: outgoing.clientMessageId };
  }

  private loseConversation(): void {
    this.reveal(null);
    this.forget();
    this.messages.set([]);
    this.activeListMessageId.set(null);
  }

  private stopInFlight(): void {
    this.inFlight?.unsubscribe();
    this.inFlight = null;
    if (this.retryTimer !== null) clearTimeout(this.retryTimer);
    this.retryTimer = null;
  }

  private remember(id: string): void {
    this.conversationId.set(id);
    try {
      localStorage.setItem(this.storageKey, id);
    } catch {
      /* storage unavailable: the conversation simply does not survive a reload */
    }
  }

  private forget(): void {
    this.conversationId.set(null);
    removeStored(this.storageKey);
  }
}

/**
 * The words sent for a question about a chosen product. The product is named in the customer's own message
 * (visible in the conversation); the server trusts no client-side facts and looks the product up itself.
 */
export function composeText(draft: string, context: ProductContext | null): string {
  if (!context) return draft;
  const details = [context.colorName, context.sizeLabel ? `מידה ${context.sizeLabel}` : null].filter(Boolean).join(', ');
  return `לגבי "${context.nameHe}"${details ? ` (${details})` : ''}: ${draft}`;
}

function newClientMessageId(): string {
  const random =
    typeof crypto !== 'undefined' && 'randomUUID' in crypto
      ? crypto.randomUUID()
      : `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 12)}`;
  return `c-${random}`.slice(0, 64);
}

function removeStored(key: string): void {
  try {
    localStorage.removeItem(key);
  } catch {
    /* ignore */
  }
}

function readStoredId(key: string): string | null {
  try {
    const id = localStorage.getItem(key);
    return id && /^[0-9a-f-]{36}$/i.test(id) ? id : null;
  } catch {
    return null;
  }
}

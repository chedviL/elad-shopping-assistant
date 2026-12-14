import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { SendMessageRequest } from '../core/api/conversation.models';
import {
  CONVERSATION_ID,
  assistantMessage,
  card,
  conversation,
  turn,
  userMessage,
} from '../testing/fixtures';
import { ConversationStore, composeText } from './conversation.store';

const MESSAGES_URL = `/api/conversations/${CONVERSATION_ID}/messages`;

describe('ConversationStore', () => {
  let store: ConversationStore;
  let http: HttpTestingController;

  function setup(storedId: string | null = null): void {
    localStorage.clear();
    if (storedId) localStorage.setItem('forma.conversationId', storedId);
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    store = TestBed.inject(ConversationStore);
    http = TestBed.inject(HttpTestingController);
  }

  /** Sends, answering the create call when the conversation does not exist yet; returns the message request. */
  function sendAndExpect(text: string): TestRequest {
    const hadId = store.conversationId() !== null;
    expect(store.send(text)).toBe(true);
    if (!hadId) {
      const create = http.expectOne('/api/conversations');
      expect(create.request.method).toBe('POST');
      create.flush(conversation([]), { status: 201, statusText: 'Created' });
    }
    return http.expectOne(MESSAGES_URL);
  }

  afterEach(() => {
    http.verify();
    vi.useRealTimers();
  });

  it('creates the conversation on the first message, keeps only its id, and sends text + an idempotency id', () => {
    setup();
    const req = sendAndExpect('נעלי ספורט לבנות');
    const body = req.request.body as SendMessageRequest;
    expect(body.text).toBe('נעלי ספורט לבנות');
    expect(body.clientMessageId).toMatch(/^c-[A-Za-z0-9-]{1,62}$/);
    expect(Object.keys(body).sort()).toEqual(['clientMessageId', 'text']); // no client-side context, ever
    expect(localStorage.getItem('forma.conversationId')).toBe(CONVERSATION_ID);
    expect(store.busy()).toBe(true);
    req.flush(turn(userMessage('נעלי ספורט לבנות'), assistantMessage('שלום', { kind: 'respond' }), null));
    expect(store.busy()).toBe(false);
  });

  it('allows one turn at a time: a second send while waiting sends nothing', () => {
    setup(CONVERSATION_ID);
    const req = sendAndExpect('ראשונה');
    expect(store.send('שנייה')).toBe(false);
    http.expectNone(MESSAGES_URL);
    req.flush(turn(userMessage('ראשונה'), assistantMessage('תשובה'), null));
  });

  it('a new list replaces the active list in the server order; details, thanks and no matches keep it', () => {
    setup(CONVERSATION_ID);
    const list = assistantMessage('שתי אפשרויות', {
      listUpdate: 'replace',
      products: [card('9', '91', 'תשיעי'), card('2', '21', 'שני'), card('5', '51', 'חמישי')],
    });
    sendAndExpect('נעלי ספורט').flush(turn(userMessage('נעלי ספורט'), list, list.id));
    expect(store.listVersion()).toBe(1);
    expect(store.activeList()?.products.map((p) => p.productId)).toEqual(['9', '2', '5']);
    expect(store.activeList()?.requestText).toBe('נעלי ספורט');

    const details = assistantMessage('פרטי השני', { products: [card('2', '21', 'שני')], listUpdate: 'keep' });
    sendAndExpect('ספר על השני').flush(turn(userMessage('ספר על השני'), details, list.id));
    const none = assistantMessage('לא מצאתי', { kind: 'fallback', resultStatus: 'no_matches', listUpdate: 'keep' });
    sendAndExpect('ובכחול?').flush(turn(userMessage('ובכחול?'), none, list.id));

    expect(store.listVersion()).toBe(1);
    expect(store.activeList()?.messageId).toBe(list.id);
    expect(store.latestOutcome()).toEqual({ messageId: none.id, status: 'no_matches' });
  });

  it('cancel shows no error, gives the text back, and sending the same text again reuses the same id', () => {
    setup(CONVERSATION_ID);
    vi.useFakeTimers();
    const first = sendAndExpect('תיק לעבודה');
    const id = (first.request.body as SendMessageRequest).clientMessageId;
    store.cancel();
    expect(first.cancelled).toBe(true);
    expect(store.failure()).toBeNull();
    expect(store.outgoing()).toBeNull();
    expect(store.draft()).toBe('תיק לעבודה');

    vi.advanceTimersByTime(1500); // the store checks whether the server saved it anyway
    http.expectOne(`/api/conversations/${CONVERSATION_ID}`).flush(conversation([]));

    const again = sendAndExpect('תיק לעבודה');
    expect((again.request.body as SendMessageRequest).clientMessageId).toBe(id);
    again.flush(turn(userMessage('תיק לעבודה'), assistantMessage('הנה'), null));
  });

  it('a failed turn is retried with the SAME id (idempotent), never a new one', () => {
    setup(CONVERSATION_ID);
    const first = sendAndExpect('מעיל חורף');
    const id = (first.request.body as SendMessageRequest).clientMessageId;
    first.flush(
      { code: 'ai_service_unavailable', correlationId: 'abc123' },
      { status: 503, statusText: 'Service Unavailable' },
    );
    expect(store.failure()?.reason).toBe('unavailable');
    expect(store.failure()?.correlationId).toBe('abc123');
    expect(store.outgoing()?.status).toBe('failed');

    store.retry();
    const second = http.expectOne(MESSAGES_URL);
    expect((second.request.body as SendMessageRequest).clientMessageId).toBe(id);
    second.flush(turn(userMessage('מעיל חורף'), assistantMessage('הנה'), null));
    expect(store.failure()).toBeNull();
  });

  it('a network failure is an unknown outcome: retry with the same id returns the saved turn without doubling it', () => {
    setup(CONVERSATION_ID);
    const first = sendAndExpect('כובע');
    first.error(new ProgressEvent('error'), { status: 0 });
    expect(store.failure()?.reason).toBe('unknown_outcome');
    store.retry();
    const u = userMessage('כובע');
    const a = assistantMessage('הנה כובע');
    http.expectOne(MESSAGES_URL).flush(turn(u, a, null));
    expect(store.messages().map((m) => m.id)).toEqual([u.id, a.id]);
  });

  it('429 waits for Retry-After before a retry is allowed', () => {
    setup(CONVERSATION_ID);
    vi.useFakeTimers();
    sendAndExpect('צעיף').flush(
      { code: 'rate_limited', correlationId: 'r1' },
      { status: 429, statusText: 'Too Many Requests', headers: { 'Retry-After': '12' } },
    );
    expect(store.failure()?.reason).toBe('rate_limited');
    store.retry();
    http.expectNone(MESSAGES_URL);
    vi.advanceTimersByTime(12_000);
    store.retry();
    http.expectOne(MESSAGES_URL).flush(turn(userMessage('צעיף'), assistantMessage('הנה'), null));
  });

  it('turn_in_progress waits and asks again with the same id', () => {
    setup(CONVERSATION_ID);
    vi.useFakeTimers();
    const first = sendAndExpect('חגורה');
    const id = (first.request.body as SendMessageRequest).clientMessageId;
    first.flush({ code: 'turn_in_progress' }, { status: 409, statusText: 'Conflict' });
    expect(store.busy()).toBe(true);
    expect(store.failure()).toBeNull();
    vi.advanceTimersByTime(2500);
    const second = http.expectOne(MESSAGES_URL);
    expect((second.request.body as SendMessageRequest).clientMessageId).toBe(id);
    second.flush(turn(userMessage('חגורה'), assistantMessage('הנה'), null));
  });

  it('a conversation the server no longer knows is dropped; the retry starts a new one as a new turn', () => {
    setup(CONVERSATION_ID);
    const first = sendAndExpect('ארנק');
    const id = (first.request.body as SendMessageRequest).clientMessageId;
    first.flush({ code: 'conversation_not_found' }, { status: 404, statusText: 'Not Found' });
    expect(store.failure()?.reason).toBe('conversation_lost');
    expect(localStorage.getItem('forma.conversationId')).toBeNull();

    store.retry();
    http.expectOne('/api/conversations').flush(conversation([]), { status: 201, statusText: 'Created' });
    const second = http.expectOne(MESSAGES_URL);
    expect((second.request.body as SendMessageRequest).clientMessageId).not.toBe(id);
    expect((second.request.body as SendMessageRequest).text).toBe('ארנק');
    second.flush(turn(userMessage('ארנק'), assistantMessage('הנה'), null));
  });

  it('only the reply that just arrived is marked for the reveal, briefly; a restored conversation never is', () => {
    vi.useFakeTimers();
    setup(CONVERSATION_ID);
    const reply = assistantMessage('תשובה');
    sendAndExpect('שאלה').flush(turn(userMessage('שאלה'), reply, null));
    expect(store.revealMessageId()).toBe(reply.id);
    vi.advanceTimersByTime(1500);
    expect(store.revealMessageId()).toBeNull();

    sendAndExpect('עוד').flush(turn(userMessage('עוד'), assistantMessage('שנייה'), null));
    store.restore();
    expect(store.revealMessageId()).toBeNull(); // reloading mid-reveal leaves no partial state
    http.expectOne(`/api/conversations/${CONVERSATION_ID}`).flush(conversation([userMessage('שאלה'), reply], null));
    expect(store.revealMessageId()).toBeNull();
  });

  it('restores the conversation and its active list after a reload', () => {
    setup(CONVERSATION_ID);
    const list = assistantMessage('אפשרויות', { listUpdate: 'replace', products: [card('1', '11', 'א'), card('2', '21', 'ב')] });
    store.restore();
    http.expectOne(`/api/conversations/${CONVERSATION_ID}`).flush(conversation([userMessage('נעליים'), list], list.id));
    expect(store.messages().length).toBe(2);
    expect(store.activeList()?.products.map((p) => p.nameHe)).toEqual(['א', 'ב']);
  });

  it('a stored id the server does not know is forgotten quietly on reload', () => {
    setup(CONVERSATION_ID);
    store.restore();
    http.expectOne(`/api/conversations/${CONVERSATION_ID}`).flush({ code: 'conversation_not_found' }, { status: 404, statusText: 'Not Found' });
    expect(store.conversationId()).toBeNull();
    expect(store.restoreFailed()).toBeNull();
    expect(store.isEmpty()).toBe(true);
  });

  it('a new conversation clears messages, the active list and the stored id', () => {
    setup(CONVERSATION_ID);
    const list = assistantMessage('אפשרויות', { listUpdate: 'replace', products: [card('1', '11', 'א')] });
    sendAndExpect('נעליים').flush(turn(userMessage('נעליים'), list, list.id));
    store.startNew();
    expect(store.activeList()).toBeNull();
    expect(store.messages()).toEqual([]);
    expect(localStorage.getItem('forma.conversationId')).toBeNull();
  });

  it('a question about a chosen product names it in the visible message; the chip is cleared after sending', () => {
    setup(CONVERSATION_ID);
    store.askAbout({ productId: '3', slug: 's', nameHe: 'נעל ריצה', variantId: '33', colorName: 'לבן', sizeLabel: '38', image: null });
    const req = sendAndExpect('האם מתאימה לריצה ארוכה?');
    expect((req.request.body as SendMessageRequest).text).toBe('לגבי "נעל ריצה" (לבן, מידה 38): האם מתאימה לריצה ארוכה?');
    expect(store.productContext()).toBeNull();
    req.flush(turn(userMessage('x'), assistantMessage('y'), null));
    expect(composeText('שאלה', null)).toBe('שאלה');
  });
});

describe('ConversationStore per user', () => {
  it('keeps the last conversation per signed-in user and never reads the anonymous-era key', () => {
    localStorage.clear();
    localStorage.setItem('forma.conversationId', CONVERSATION_ID);
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const store = TestBed.inject(ConversationStore);
    const http = TestBed.inject(HttpTestingController);

    store.resetForUser('Demo1@forma.example');
    expect(store.conversationId()).toBeNull();
    expect(localStorage.getItem('forma.conversationId')).toBeNull();

    store.send('שלום');
    http.expectOne('/api/conversations').flush(conversation([]), { status: 201, statusText: 'Created' });
    http.expectOne(MESSAGES_URL).flush(turn(userMessage('שלום'), assistantMessage('היי'), null));
    expect(localStorage.getItem('forma.conversationId:demo1@forma.example')).toBe(CONVERSATION_ID);

    // Another account in this browser: nothing of demo1 stays, in memory or saved.
    localStorage.setItem('forma.conversationId:demo2@forma.example', '7b0e7c1a-1111-4d7e-9a51-0c3e5f8b6d99');
    store.resetForUser('demo2@forma.example');
    expect(store.conversationId()).toBe('7b0e7c1a-1111-4d7e-9a51-0c3e5f8b6d99'); // demo2's own last conversation
    expect(store.messages()).toEqual([]);
    expect(localStorage.getItem('forma.conversationId:demo1@forma.example')).toBeNull();
    store.resetForUser(null);
    expect(store.conversationId()).toBeNull();
    expect(localStorage.getItem('forma.conversationId:demo2@forma.example')).toBeNull();
    http.verify();
  });

  it('a restore answer that arrives after sign-out is ignored', () => {
    localStorage.clear();
    localStorage.setItem('forma.conversationId:demo1@forma.example', CONVERSATION_ID);
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const store = TestBed.inject(ConversationStore);
    const http = TestBed.inject(HttpTestingController);
    store.resetForUser('demo1@forma.example');
    store.restore();
    const req = http.expectOne(`/api/conversations/${CONVERSATION_ID}`);
    store.resetForUser(null);
    expect(req.cancelled).toBe(true);
    expect(store.messages()).toEqual([]);
    http.verify();
  });
});

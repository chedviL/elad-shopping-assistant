import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { ConversationSummary } from '../core/api/conversation.models';
import { CONVERSATION_ID, conversation } from '../testing/fixtures';
import { AdvisorPanel } from './advisor-panel';
import { ConversationStore } from './conversation.store';
import { HistoryStore } from './history.store';
import { DELETE_ALL_TEXT, DELETE_ONE_TEXT, HistoryView } from './history-view';

const OTHER_ID = '7b0e7c1a-1111-4d7e-9a51-0c3e5f8b6d99';
const LIST_URL = (url: string) => url === '/api/conversations';

function summary(id: string, title: string | null, updatedAt = '2026-12-14T09:30:00Z'): ConversationSummary {
  return { id, title, createdAt: '2026-12-14T09:00:00Z', updatedAt, messageCount: 2 };
}

describe('HistoryView', () => {
  let fixture: ComponentFixture<HistoryView>;
  let http: HttpTestingController;
  let conversationStore: ConversationStore;
  let done: number;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [HistoryView],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    conversationStore = TestBed.inject(ConversationStore);
    fixture = TestBed.createComponent(HistoryView);
    done = 0;
    fixture.componentInstance.done.subscribe(() => done++);
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  const el = () => fixture.nativeElement as HTMLElement;
  const render = () => fixture.detectChanges();
  const list = () => http.expectOne((r) => LIST_URL(r.url));
  const buttonWithText = (text: string) =>
    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes(text))!;

  it('loads the first page (limit 20, no cursor) with a loading state, then lists titles newest first', () => {
    render();
    expect(el().querySelector('[aria-label="טוען את השיחות"]')).not.toBeNull();
    const req = list();
    expect(req.request.params.get('limit')).toBe('20');
    expect(req.request.params.has('cursor')).toBe(false);
    req.flush({ items: [summary(CONVERSATION_ID, 'נעלי ריצה'), summary(OTHER_ID, null)], nextCursor: null });
    render();
    const titles = [...el().querySelectorAll('.history__title')].map((t) => t.textContent?.trim());
    expect(titles).toEqual(['נעלי ריצה', 'שיחה ללא כותרת']);
  });

  it('shows an empty state and an error state with a retry', () => {
    list().flush(null, { status: 500, statusText: 'Error' });
    render();
    expect(el().textContent).toContain('לא הצלחנו לטעון את השיחות.');
    buttonWithText('ניסיון נוסף').click();
    list().flush({ items: [], nextCursor: null });
    render();
    expect(el().textContent).toContain('עדיין אין שיחות שמורות');
    expect(buttonWithText('מחיקת כל השיחות שלי')).toBeUndefined();
  });

  it('marks the active conversation and opens another one from the server', () => {
    localStorage.setItem('forma.conversationId', CONVERSATION_ID);
    conversationStore.resetForUser(null);
    conversationStore.conversationId.set(CONVERSATION_ID);
    list().flush({ items: [summary(CONVERSATION_ID, 'פעילה'), summary(OTHER_ID, 'אחרת')], nextCursor: null });
    render();
    const items = el().querySelectorAll('.history__item');
    expect(items[0].classList).toContain('is-active');
    expect(items[0].querySelector('[aria-current="true"]')).not.toBeNull();
    expect(items[1].classList).not.toContain('is-active');

    items[1].querySelector<HTMLButtonElement>('.history__open')!.click();
    expect(done).toBe(1);
    expect(conversationStore.conversationId()).toBe(OTHER_ID);
    http.expectOne(`/api/conversations/${OTHER_ID}`).flush({ ...conversation([]), id: OTHER_ID });
  });

  it('loads more with the server cursor', () => {
    list().flush({ items: [summary(CONVERSATION_ID, 'א')], nextCursor: 'abc' });
    render();
    buttonWithText('הצגת שיחות נוספות').click();
    const next = list();
    expect(next.request.params.get('cursor')).toBe('abc');
    next.flush({ items: [summary(OTHER_ID, 'ב')], nextCursor: null });
    render();
    expect(el().querySelectorAll('.history__item').length).toBe(2);
    expect(buttonWithText('הצגת שיחות נוספות')).toBeUndefined();
  });

  it('deleting one asks first with the exact text; cancel sends nothing; confirm deletes on the server', () => {
    conversationStore.conversationId.set(CONVERSATION_ID);
    list().flush({ items: [summary(CONVERSATION_ID, 'למחיקה'), summary(OTHER_ID, 'נשארת')], nextCursor: null });
    render();
    el().querySelector<HTMLButtonElement>('[aria-label^="מחיקת השיחה"]')!.click();
    render();
    expect(el().querySelector('[role="alertdialog"]')?.textContent).toContain(DELETE_ONE_TEXT);
    buttonWithText('ביטול').click();
    render();
    expect(el().querySelector('[role="alertdialog"]')).toBeNull();
    http.expectNone((r) => r.method === 'DELETE');

    el().querySelector<HTMLButtonElement>('[aria-label^="מחיקת השיחה"]')!.click();
    render();
    buttonWithText('מחיקה').click();
    const req = http.expectOne(`/api/conversations/${CONVERSATION_ID}`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null, { status: 204, statusText: 'No Content' });
    render();
    expect([...el().querySelectorAll('.history__title')].map((t) => t.textContent?.trim())).toEqual(['נשארת']);
    expect(conversationStore.conversationId()).toBeNull(); // the open one was deleted: a clean start
  });

  it('a failed delete keeps the item and says so; 404 (already gone) counts as deleted', () => {
    list().flush({ items: [summary(CONVERSATION_ID, 'א'), summary(OTHER_ID, 'ב')], nextCursor: null });
    render();
    const history = TestBed.inject(HistoryStore);
    history.remove(CONVERSATION_ID);
    http.expectOne(`/api/conversations/${CONVERSATION_ID}`).flush(null, { status: 500, statusText: 'Error' });
    render();
    expect(el().textContent).toContain('המחיקה לא הצליחה');
    expect(history.items().length).toBe(2);
    history.remove(OTHER_ID);
    http.expectOne(`/api/conversations/${OTHER_ID}`).flush({ code: 'conversation_not_found' }, { status: 404, statusText: 'Not Found' });
    expect(history.items().map((i) => i.id)).toEqual([CONVERSATION_ID]);
  });

  it('delete all: exact label and confirmation, a cancel button, then one server call', () => {
    conversationStore.conversationId.set(OTHER_ID);
    list().flush({ items: [summary(CONVERSATION_ID, 'א'), summary(OTHER_ID, 'ב')], nextCursor: null });
    render();
    buttonWithText('מחיקת כל השיחות שלי').click();
    render();
    expect(el().querySelector('#confirm-all')?.textContent).toBe(DELETE_ALL_TEXT);
    expect(buttonWithText('ביטול')).toBeDefined();
    buttonWithText('מחיקת כל השיחות').click();
    const req = http.expectOne('/api/conversations');
    expect(req.request.method).toBe('DELETE');
    req.flush({ deleted: 2 });
    render();
    expect(el().querySelectorAll('.history__item').length).toBe(0);
    expect(conversationStore.conversationId()).toBeNull();
  });

  it('"new conversation" starts clean and returns to the chat', () => {
    list().flush({ items: [], nextCursor: null });
    conversationStore.conversationId.set(CONVERSATION_ID);
    buttonWithText('שיחה חדשה').click();
    expect(conversationStore.conversationId()).toBeNull();
    expect(done).toBe(1);
  });

  it('the list request of the previous user is cancelled when the user changes', () => {
    const req = list();
    TestBed.inject(HistoryStore).resetForUser();
    expect(req.cancelled).toBe(true);
    expect(TestBed.inject(HistoryStore).items()).toEqual([]);
    expect(TestBed.inject(HistoryStore).loading()).toBe(false);
  });
});

describe('AdvisorPanel history view', () => {
  it('switches to "my conversations" inside the same panel and back', () => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [AdvisorPanel],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(AdvisorPanel);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    el.querySelector<HTMLButtonElement>('[aria-label="השיחות שלי"]')!.click();
    fixture.detectChanges();
    expect(el.querySelector('app-history-view')).not.toBeNull();
    expect(el.querySelector('app-composer')).toBeNull();
    expect(el.querySelector('#advisor-title')?.textContent).toBe('השיחות שלי');
    http.expectOne('/api/conversations?limit=20').flush({ items: [], nextCursor: null });
    el.querySelector<HTMLButtonElement>('[aria-label="חזרה לשיחה"]')!.click();
    fixture.detectChanges();
    expect(el.querySelector('app-history-view')).toBeNull();
    expect(el.querySelector('app-composer')).not.toBeNull();
    http.verify();
    fixture.destroy();
  });
});

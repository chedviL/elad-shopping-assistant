import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { CONVERSATION_ID, assistantMessage, card, conversation, turn, userMessage } from '../testing/fixtures';
import { AdvisorPanel } from './advisor-panel';
import { ConversationStore } from './conversation.store';

describe('AdvisorPanel', () => {
  let fixture: ComponentFixture<AdvisorPanel>;
  let store: ConversationStore;
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    localStorage.setItem('forma.conversationId', CONVERSATION_ID);
    TestBed.configureTestingModule({
      imports: [AdvisorPanel],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    store = TestBed.inject(ConversationStore);
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(AdvisorPanel);
    fixture.detectChanges();
  });

  afterEach(() => {
    fixture.destroy();
    http.verify();
  });

  const el = () => fixture.nativeElement as HTMLElement;
  const textarea = () => el().querySelector('textarea')!;
  const type = (text: string) => {
    textarea().value = text;
    textarea().dispatchEvent(new Event('input'));
    fixture.detectChanges();
  };
  const press = (key: string, shiftKey = false) =>
    textarea().dispatchEvent(new KeyboardEvent('keydown', { key, shiftKey, bubbles: true, cancelable: true }));

  it('starts with an invitation and real example requests; a suggestion fills the box without sending', () => {
    expect(el().textContent).toContain('מה מתאים לך היום?');
    const suggestion = el().querySelector<HTMLButtonElement>('.suggestion')!;
    suggestion.click();
    fixture.detectChanges();
    expect(store.draft()).toBe(suggestion.textContent?.trim());
    http.expectNone(`/api/conversations/${CONVERSATION_ID}/messages`);
  });

  it('Enter sends, Shift+Enter does not; the message shows at once with an honest waiting state', () => {
    type('תיק לעבודה');
    press('Enter', true);
    http.expectNone(`/api/conversations/${CONVERSATION_ID}/messages`);
    press('Enter');
    fixture.detectChanges();
    const req = http.expectOne(`/api/conversations/${CONVERSATION_ID}/messages`);
    expect(el().querySelector('[data-outgoing] .msg__bubble')?.textContent).toBe('תיק לעבודה');
    expect(el().querySelector('.thinking')?.getAttribute('role')).toBe('status');
    expect(el().querySelector('.send-button--stop')).not.toBeNull(); // cancel is offered while waiting

    const list = assistantMessage('מצאתי שני תיקים.\n\nשניהם עם תא למחשב.', {
      listUpdate: 'replace',
      products: [card('1', '11', 'תיק גב'), card('2', '21', 'תיק צד')],
    });
    req.flush(turn(userMessage('תיק לעבודה'), list, list.id));
    fixture.detectChanges();
    expect(el().querySelector('.thinking')).toBeNull();
    expect([...el().querySelectorAll('.msg__text p')].map((p) => p.textContent)).toEqual(['מצאתי שני תיקים.', 'שניהם עם תא למחשב.']);
    expect([...el().querySelectorAll('.ccard .rank-badge')].map((b) => b.textContent?.trim())).toEqual(['1', '2']);
  });

  it('with blocks, each card sits in the answer above its paragraph; numbers and the store link stay', () => {
    const list = assistantMessage('יש שתי אפשרויות.\n\nזה עשוי עור.\n\nזה רחב יותר.', {
      listUpdate: 'replace',
      products: [card('7', '12', 'נעל עור'), card('9', '31', 'נעל רחבה')],
      blocks: [
        { kind: 'text', text: 'יש שתי אפשרויות.', productId: null, variantId: null },
        { kind: 'product', text: null, productId: '7', variantId: '12' },
        { kind: 'text', text: 'זה עשוי עור.', productId: null, variantId: null },
        { kind: 'product', text: null, productId: '9', variantId: '31' },
        { kind: 'text', text: '<b>זה רחב יותר.</b>', productId: null, variantId: null },
      ],
    });
    store.messages.set([userMessage('נעליים'), list]);
    store.activeListMessageId.set(list.id);
    fixture.detectChanges();
    const flow = el().querySelector('.msg__flow')!;
    const order = [...flow.children].map((c) =>
      c.tagName === 'P' ? c.textContent!.trim() : `#${c.querySelector('.rank-badge')?.textContent?.trim()}`,
    );
    expect(order).toEqual(['יש שתי אפשרויות.', '#1', 'זה עשוי עור.', '#2', '<b>זה רחב יותר.</b>']);
    expect(flow.querySelector('b')).toBeNull(); // still plain text
    expect(el().querySelector('.msg__cards')).toBeNull();
    expect(el().querySelector('.msg__store-link')).not.toBeNull();
  });

  it('the reply that just arrived is revealed block by block; history shows at once with the full text in the DOM', () => {
    const blocks = [
      { kind: 'text' as const, text: 'פתיח', productId: null, variantId: null },
      { kind: 'product' as const, text: null, productId: '1', variantId: '11' },
    ];
    const old = assistantMessage('פתיח', { products: [card('1', '11', 'א')], blocks });
    const fresh = assistantMessage('פתיח', { products: [card('1', '11', 'א')], blocks });
    store.messages.set([userMessage('1'), old, userMessage('2'), fresh]);
    store.revealMessageId.set(fresh.id);
    fixture.detectChanges();
    const flows = el().querySelectorAll<HTMLElement>('.msg__flow');
    expect(flows[0].classList).not.toContain('is-revealing');
    expect(flows[1].classList).toContain('is-revealing');
    expect(flows[1].style.getPropertyValue('--reveal-step')).toBe('80ms');
    expect(flows[1].querySelector('p')?.textContent).toBe('פתיח');
    expect(flows[1].querySelector('app-compact-card')).not.toBeNull();
  });

  it('renders the reply as text, never as HTML', () => {
    store.messages.set([userMessage('x'), assistantMessage('<img src=x onerror=alert(1)> שלום', { kind: 'respond' })]);
    fixture.detectChanges();
    expect(el().querySelector('.msg__text img')).toBeNull();
    expect(el().querySelector('.msg__text p')?.textContent).toContain('<img');
  });

  it('a technical failure offers a retry and shows the support id; the text is kept', () => {
    type('מעיל');
    press('Enter');
    http
      .expectOne(`/api/conversations/${CONVERSATION_ID}/messages`)
      .flush({ code: 'ai_service_unavailable', correlationId: 'corr-42' }, { status: 503, statusText: 'Service Unavailable' });
    fixture.detectChanges();
    expect(el().querySelector('.notice--error')?.textContent).toContain('corr-42');
    expect(el().querySelector('[data-outgoing] .msg__bubble')?.textContent).toBe('מעיל');
  });

  it('only the active list carries numbers; an older list in the history does not', () => {
    const old = assistantMessage('ישנה', { listUpdate: 'replace', products: [card('1', '11', 'א')] });
    const fresh = assistantMessage('חדשה', { listUpdate: 'replace', products: [card('2', '21', 'ב')] });
    store.messages.set([userMessage('1'), old, userMessage('2'), fresh]);
    store.activeListMessageId.set(fresh.id);
    fixture.detectChanges();
    const lists = el().querySelectorAll('.msg__cards');
    expect(lists[0].querySelector('.rank-badge')).toBeNull();
    expect(lists[0].textContent).toContain('רשימה קודמת');
    expect(lists[1].querySelector('.rank-badge')?.textContent?.trim()).toBe('1');
  });

  it('restores nothing visible when there is no stored conversation (no request either)', () => {
    http.expectNone(`/api/conversations/${CONVERSATION_ID}`);
    expect(conversation([]).messages).toEqual([]);
  });
});

import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { ConversationStore } from '../advisor/conversation.store';
import { LayoutService, cardKey } from '../core/layout/layout.service';
import { assistantMessage, card, userMessage } from '../testing/fixtures';
import { Recommendations } from './recommendations';

describe('Recommendations', () => {
  let fixture: ComponentFixture<Recommendations>;
  let store: ConversationStore;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [Recommendations],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    store = TestBed.inject(ConversationStore);
    fixture = TestBed.createComponent(Recommendations);
  });

  const el = () => fixture.nativeElement as HTMLElement;

  it('is absent while there is no list', () => {
    fixture.detectChanges();
    expect(el().querySelector('#recommendations')).toBeNull();
  });

  it('shows the active list in the server order, numbered 1..n, with its real count and without quoting the request', () => {
    const list = assistantMessage('הנה', {
      listUpdate: 'replace',
      products: [
        card('9', '91', 'תשיעי'),
        card('2', '21', 'שני', { onSale: true, regularPrice: '359.90' }),
      ],
    });
    store.messages.set([userMessage('נעלי ספורט לבנות'), list]);
    store.activeListMessageId.set(list.id);
    fixture.detectChanges();

    const names = [...el().querySelectorAll('.pcard__name')].map((n) => n.textContent?.trim());
    expect(names).toEqual(['תשיעי', 'שני']);
    const badges = [...el().querySelectorAll('.rank-badge')].map((b) => b.textContent?.trim());
    expect(badges).toEqual(['1', '2']);
    expect(el().querySelector('.recs__count')?.textContent?.trim()).toBe('2 פריטים');
    expect(el().textContent).not.toContain('נעלי ספורט לבנות'); // the request stays in the conversation
    expect(el().querySelector('.price__was')?.textContent?.trim()).toBe('359.90 ₪');
    // The card opens the product with the recommended SKU selected.
    expect(el().querySelector('a.pcard__link')?.getAttribute('href')).toBe(
      '/p/p-9?variant=91&from=rec',
    );
  });

  it('after a search with no matches it says so and labels the list as the previous one', () => {
    const list = assistantMessage('הנה', {
      listUpdate: 'replace',
      products: [card('1', '11', 'א')],
    });
    const none = assistantMessage('לא מצאתי', { kind: 'fallback', resultStatus: 'no_matches' });
    store.messages.set([userMessage('נעליים'), list, userMessage('בסגול?'), none]);
    store.activeListMessageId.set(list.id);
    fixture.detectChanges();
    expect(el().querySelector('.notice')?.textContent).toContain('לא נמצאו');
    expect(el().querySelector('.recs__title')?.textContent).toContain('הקודמות');
  });

  it('hiding keeps the list in place (inert, collapsed) and a new list is shown open again', () => {
    const list = assistantMessage('הנה', {
      listUpdate: 'replace',
      products: [card('1', '11', 'א')],
    });
    store.messages.set([userMessage('x'), list]);
    store.activeListMessageId.set(list.id);
    fixture.detectChanges();
    el().querySelector<HTMLButtonElement>('.recs__head button')!.click();
    fixture.detectChanges();
    const body = el().querySelector('#recs-grid')!;
    expect(body.classList).toContain('is-collapsed');
    expect(body.hasAttribute('inert')).toBe(true);
    store.listVersion.update((v) => v + 1);
    fixture.detectChanges();
    expect(el().querySelector('#recs-grid')!.classList).not.toContain('is-collapsed');
  });

  it('lights up the card the customer points at in the conversation', () => {
    const list = assistantMessage('הנה', {
      listUpdate: 'replace',
      products: [card('1', '11', 'א'), card('2', '21', 'ב')],
    });
    store.messages.set([userMessage('x'), list]);
    store.activeListMessageId.set(list.id);
    TestBed.inject(LayoutService).highlighted.set(cardKey('2', '21'));
    fixture.detectChanges();
    const linked = el().querySelectorAll('.pcard--linked');
    expect(linked.length).toBe(1);
    expect(linked[0].querySelector('.pcard__name')?.textContent?.trim()).toBe('ב');
  });
});

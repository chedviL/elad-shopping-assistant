import { MessageBlock } from '../core/api/conversation.models';
import { assistantMessage, card } from '../testing/fixtures';
import { layoutBlocks, revealStepMs } from './advisor-message';

const text = (t: string): MessageBlock => ({ kind: 'text', text: t, productId: null, variantId: null });
const product = (productId: string, variantId: string): MessageBlock => ({ kind: 'product', text: null, productId, variantId });

describe('layoutBlocks', () => {
  const products = [card('7', '12', 'נעל עור'), card('9', '31', 'נעל רחבה')];

  it('lays the answer out in the server order, each card matched by productId + variantId', () => {
    const m = assistantMessage('פתיח\n\nעור\n\nרחבה', {
      products,
      blocks: [text('פתיח'), product('7', '12'), text('עור'), product('9', '31'), text('רחבה')],
    });
    expect(layoutBlocks(m)?.map((i) => (i.kind === 'text' ? i.text : `#${i.index + 1}:${i.card.nameHe}`))).toEqual([
      'פתיח',
      'עור',
      '#1:נעל עור',
      'רחבה',
      '#2:נעל רחבה',
    ]);
  });

  it('null blocks keep the plain layout', () => {
    expect(layoutBlocks(assistantMessage('x', { products }))).toBeNull();
  });

  it('falls back to the plain layout when a card would be lost, unknown, repeated or reordered', () => {
    const cases: MessageBlock[][] = [
      [text('א'), product('7', '12')], // second card missing
      [product('7', '12'), product('9', '99')], // unknown SKU (same product, other variant)
      [product('7', '12'), product('7', '12'), product('9', '31')], // repeated
      [product('9', '31'), product('7', '12')], // out of order
    ];
    for (const blocks of cases) expect(layoutBlocks(assistantMessage('x', { products, blocks }))).toBeNull();
  });
});

describe('revealStepMs', () => {
  it('keeps the whole reveal within ~600ms (last block starts by 440ms, fades 160ms)', () => {
    expect(revealStepMs(1)).toBe(0);
    expect(revealStepMs(3)).toBe(80);
    for (const n of [2, 5, 7, 12, 30]) expect(revealStepMs(n) * (n - 1)).toBeLessThanOrEqual(440);
  });
});

import { MessageBlock } from '../core/api/conversation.models';
import { assistantMessage, card } from '../testing/fixtures';
import { FlowUnit, flowUnits, paragraphsOf, revealStepMs } from './advisor-message';

const text = (t: string): MessageBlock => ({
  kind: 'text',
  text: t,
  productId: null,
  variantId: null,
});
const product = (productId: string, variantId: string): MessageBlock => ({
  kind: 'product',
  text: null,
  productId,
  variantId,
});

/** A compact picture of the units: "t:…" a paragraph, "p#n:…" one card with its paragraph, "g#n,#m:…" a group. */
const describe_ = (units: FlowUnit[] | null) =>
  units?.map((u) =>
    u.kind === 'text'
      ? `t:${u.text}`
      : u.kind === 'pick'
        ? `p#${u.item.index + 1}:${u.text ?? '-'}`
        : `g${u.items.map((i) => `#${i.index + 1}`).join(',')}:${u.text ?? '-'}`,
  );

describe('flowUnits', () => {
  const products = [
    card('7', '12', 'נעל עור'),
    card('9', '31', 'נעל רחבה'),
    card('4', '40', 'נעל שלישית'),
  ];

  it('a card followed by its paragraph becomes one unit; the opening and the closing stay paragraphs', () => {
    const m = assistantMessage('פתיח\n\nעור\n\nרחבה\n\nשאלה', {
      products: products.slice(0, 2),
      blocks: [
        text('פתיח'),
        product('7', '12'),
        text('עור'),
        product('9', '31'),
        text('רחבה'),
        text('שאלה'),
      ],
    });
    expect(describe_(flowUnits(m))).toEqual(['t:פתיח', 'p#1:עור', 'p#2:רחבה', 't:שאלה']);
  });

  it('cards in a row before one paragraph form a group (the paragraph talks about all of them, e.g. a comparison)', () => {
    const m = assistantMessage('פתיח\n\nהשוואה\n\nסיום', {
      products: products.slice(0, 2),
      blocks: [text('פתיח'), product('7', '12'), product('9', '31'), text('השוואה'), text('סיום')],
    });
    expect(describe_(flowUnits(m))).toEqual(['t:פתיח', 'g#1,#2:השוואה', 't:סיום']);
  });

  it('cards that no paragraph names come last, alone or as a group, numbers unchanged', () => {
    const one = assistantMessage('פתיח', {
      products: products.slice(0, 1),
      blocks: [text('פתיח'), product('7', '12')],
    });
    expect(describe_(flowUnits(one))).toEqual(['t:פתיח', 'p#1:-']);
    const three = assistantMessage('פתיח\n\nעור', {
      products,
      blocks: [
        text('פתיח'),
        product('7', '12'),
        text('עור'),
        product('9', '31'),
        product('4', '40'),
      ],
    });
    expect(describe_(flowUnits(three))).toEqual(['t:פתיח', 'p#1:עור', 'g#2,#3:-']);
  });

  it('null blocks keep the plain layout', () => {
    expect(flowUnits(assistantMessage('x', { products }))).toBeNull();
  });

  it('falls back to the plain layout when a card would be lost, unknown, repeated or reordered', () => {
    const two = products.slice(0, 2);
    const cases: MessageBlock[][] = [
      [text('א'), product('7', '12')], // second card missing
      [product('7', '12'), product('9', '99')], // unknown SKU (same product, other variant)
      [product('7', '12'), product('7', '12'), product('9', '31')], // repeated
      [product('9', '31'), product('7', '12')], // out of order
    ];
    for (const blocks of cases)
      expect(flowUnits(assistantMessage('x', { products: two, blocks }))).toBeNull();
  });
});

describe('paragraphsOf', () => {
  it('splits on blank lines and keeps single new lines inside a paragraph', () => {
    expect(paragraphsOf('א\n\n  ב\nג  \n\n\n')).toEqual(['א', 'ב\nג']);
  });
});

describe('revealStepMs', () => {
  it('keeps the whole reveal within ~600ms (last unit starts by 360ms, fades 220ms)', () => {
    expect(revealStepMs(1)).toBe(0);
    expect(revealStepMs(3)).toBe(70);
    for (const n of [2, 5, 7, 12, 30]) expect(revealStepMs(n) * (n - 1)).toBeLessThanOrEqual(360);
  });
});

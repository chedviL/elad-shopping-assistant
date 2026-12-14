import { CategoryNode } from '../core/api/catalog.models';
import { featured } from './category-covers';

const node = (slug: string, productCount: number, children: CategoryNode[] = []): CategoryNode => ({
  slug,
  nameHe: slug,
  productCount,
  children,
});

describe('featured categories', () => {
  it('takes second-level categories in turns across departments, skipping thin ones', () => {
    const roots = [
      node('clothing', 30, [node('tops', 20), node('dresses', 9), node('sleepwear', 4)]),
      node('footwear', 20, [node('sneakers', 15), node('slippers', 2)]),
      node('bags', 10, [node('backpacks', 8)]),
    ];
    expect(featured(roots).map((f) => `${f.root.slug}/${f.node.slug}`)).toEqual([
      'clothing/tops',
      'footwear/sneakers',
      'bags/backpacks',
      'clothing/dresses',
      'clothing/sleepwear',
    ]);
  });
});

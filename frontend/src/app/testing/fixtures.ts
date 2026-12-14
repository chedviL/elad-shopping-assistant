// Test data shaped exactly like the public contract (docs/ANGULAR_API_HANDOFF.md). Used by unit tests only.
import { ProductDetails, ProductSummary } from '../core/api/catalog.models';
import { Conversation, Message, ProductCard, Turn } from '../core/api/conversation.models';

export const CONVERSATION_ID = '3f1c9c4e-2a7b-4d7e-9a51-0c3e5f8b6d21';

export function card(productId: string, variantId: string, name: string, extra: Partial<ProductCard> = {}): ProductCard {
  return {
    productId,
    productSlug: `p-${productId}`,
    nameHe: name,
    category: 'sneakers',
    variantId,
    sku: `SKU-${variantId}`,
    colorName: 'לבן',
    sizeLabel: '38',
    effectivePrice: '279.90',
    regularPrice: null,
    onSale: false,
    matchClass: 'structured_pass',
    image: { url: null, altText: name },
    ...extra,
  };
}

let sequence = 0;

export function userMessage(text: string, clientMessageId: string | null = null): Message {
  sequence++;
  return {
    id: `00000000-0000-0000-0000-${String(sequence).padStart(12, '0')}`,
    role: 'user',
    text,
    createdAt: '2026-12-12T17:31:02.114+00:00',
    clientMessageId,
    kind: null,
    verification: null,
    resultStatus: null,
    products: [],
    listUpdate: null,
    blocks: null,
  };
}

export function assistantMessage(text: string, extra: Partial<Message> = {}): Message {
  sequence++;
  return {
    id: `00000000-0000-0000-0000-${String(sequence).padStart(12, '0')}`,
    role: 'assistant',
    text,
    createdAt: '2026-12-12T17:31:09.870+00:00',
    clientMessageId: null,
    kind: 'answer',
    verification: 'verified',
    resultStatus: 'success',
    products: [],
    listUpdate: 'keep',
    blocks: null,
    ...extra,
  };
}

export function turn(user: Message, assistant: Message, activeListMessageId: string | null): Turn {
  return { conversationId: CONVERSATION_ID, userMessage: user, assistantMessage: assistant, activeListMessageId };
}

export function conversation(messages: Message[], activeListMessageId: string | null = null): Conversation {
  return { id: CONVERSATION_ID, title: null, createdAt: '', updatedAt: '', messages, activeListMessageId };
}

export function summary(productId: string, extra: Partial<ProductSummary> = {}): ProductSummary {
  return {
    productId,
    slug: `p-${productId}`,
    nameHe: `מוצר ${productId}`,
    brand: 'Stride Lab',
    descriptionHe: 'תיאור',
    category: { slug: 'sneakers', nameHe: 'סניקרס' },
    variant: {
      variantId: `v${productId}`,
      sku: `SKU-${productId}`,
      colorCode: 'white',
      colorName: 'לבן',
      effectivePrice: '199.00',
      regularPrice: null,
      onSale: false,
      image: null,
    },
    priceFrom: false,
    colors: [{ code: 'white', nameHe: 'לבן', hex: '#FFFFFF' }],
    inStock: true,
    ...extra,
  };
}

/**
 * city-running-shoe from the development seed: black/38 349 sold out, black/40 349, white/38 299→199;
 * a general image and a white one.
 */
export function shoeDetails(): ProductDetails {
  return {
    productId: '3',
    slug: 'city-running-shoe',
    nameHe: 'נעל ריצה עירונית',
    brand: null,
    descriptionHe: 'נעל ריצה קלה',
    breadcrumb: [
      { slug: 'footwear', nameHe: 'הנעלה' },
      { slug: 'running-shoes', nameHe: 'נעלי ריצה' },
    ],
    colors: [
      { code: 'black', nameHe: 'שחור', hex: '#111111' },
      { code: 'white', nameHe: 'לבן', hex: '#FFFFFF' },
    ],
    sizes: [
      { label: '38', sortOrder: 38 },
      { label: '40', sortOrder: 40 },
    ],
    sizeSystem: 'footwear_eu',
    variants: [
      { variantId: '31', sku: 'SHOE-CR-BLK-38', colorCode: 'black', sizeLabel: '38', effectivePrice: '349.00', regularPrice: null, onSale: false, inStock: false },
      { variantId: '32', sku: 'SHOE-CR-BLK-40', colorCode: 'black', sizeLabel: '40', effectivePrice: '349.00', regularPrice: null, onSale: false, inStock: true },
      { variantId: '33', sku: 'SHOE-CR-WHT-38', colorCode: 'white', sizeLabel: '38', effectivePrice: '199.00', regularPrice: '299.00', onSale: true, inStock: true },
    ],
    images: [
      { colorCode: null, url: 'https://img.test/main.webp', altText: 'נעל', isPrimary: true },
      { colorCode: 'white', url: 'https://img.test/white.webp', altText: 'נעל לבנה', isPrimary: false },
    ],
    attributes: [{ key: 'material', labelHe: 'חומר', value: 'רשת' }],
    defaultVariantId: '33',
  };
}

// TypeScript mirror of the public chat contract (docs/ANGULAR_API_HANDOFF.md,
// Shopping.Application/Conversations/ConversationContracts.cs). Field names are pinned by an integration test.

import { ImageRef } from './catalog.models';

export type ReplyKind = 'answer' | 'respond' | 'clarify' | 'unsupported' | 'fallback' | 'technical_error';
export type ResultStatus = 'success' | 'no_matches' | 'insufficient_evidence' | 'incomplete_search';
/** replace = this reply's products became the active list; keep = the active list did not change. */
export type ListUpdate = 'replace' | 'keep';

/** One SKU checked on live data in that turn (a snapshot of what the customer saw then). */
export interface ProductCard {
  productId: string;
  productSlug: string | null;
  nameHe: string;
  category: string | null;
  variantId: string | null;
  sku: string | null;
  colorName: string | null;
  sizeLabel: string | null;
  effectivePrice: string | null;
  regularPrice: string | null;
  onSale: boolean;
  matchClass: string | null;
  image: ImageRef | null;
}

/**
 * One piece of a verified answer, in reading order: a paragraph of the verified text, or the card of one SKU from the
 * same message's products (matched by productId + variantId, never by name or position).
 */
export interface MessageBlock {
  kind: 'text' | 'product';
  text: string | null;
  productId: string | null;
  variantId: string | null;
}

export interface Message {
  id: string;
  role: 'user' | 'assistant';
  text: string;
  createdAt: string;
  clientMessageId: string | null;
  kind: ReplyKind | null;
  verification: string | null;
  resultStatus: ResultStatus | null;
  products: ProductCard[];
  listUpdate: ListUpdate | null;
  /** Answer laid out with its cards in place; null for user messages, fallbacks and older messages. */
  blocks: MessageBlock[] | null;
}

export interface Conversation {
  id: string;
  createdAt: string;
  updatedAt: string;
  messages: Message[];
  activeListMessageId: string | null;
  /** From the first user message (plain text); null before the first turn. */
  title: string | null;
}

/** One row of "my conversations" (no messages). */
export interface ConversationSummary {
  id: string;
  title: string | null;
  createdAt: string;
  updatedAt: string;
  messageCount: number;
}

export interface ConversationList {
  items: ConversationSummary[];
  /** Pass back as ?cursor= for the next (older) page; null = no more. */
  nextCursor: string | null;
}

export interface Turn {
  conversationId: string;
  userMessage: Message;
  assistantMessage: Message;
  activeListMessageId: string | null;
}

export interface SendMessageRequest {
  clientMessageId: string;
  text: string;
}

/** Server limit (ConversationService.MaxMessageLength). */
export const MAX_MESSAGE_LENGTH = 2000;

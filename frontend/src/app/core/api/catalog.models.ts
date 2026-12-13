// TypeScript mirror of the .NET storefront contract (Shopping.Application/Catalog/Storefront/StorefrontContracts.cs).
// Prices are decimal strings in ILS ("279.90"), shown as received: the client never computes a price or a discount.

export interface CategoryNode {
  slug: string;
  nameHe: string;
  productCount: number;
  children: CategoryNode[];
}

export interface CategoryTree {
  roots: CategoryNode[];
}

export interface CategoryRef {
  slug: string;
  nameHe: string;
}

export interface ColorOption {
  code: string;
  nameHe: string;
  hex: string;
}

/** An image the browser can load. url = null: there is an image but no URL can be issued now (placeholder). */
export interface ImageRef {
  url: string | null;
  altText: string;
}

/** The one SKU a storefront card shows: its price, color and that color's image. */
export interface ShownVariant {
  variantId: string;
  sku: string;
  colorCode: string | null;
  colorName: string | null;
  effectivePrice: string;
  regularPrice: string | null;
  onSale: boolean;
  image: ImageRef | null;
}

export interface ProductSummary {
  productId: string;
  slug: string;
  nameHe: string;
  brand: string | null;
  descriptionHe: string;
  category: CategoryRef;
  variant: ShownVariant;
  /** The shown price is the lowest available one and other SKUs cost more ("החל מ־"). */
  priceFrom: boolean;
  colors: ColorOption[];
  inStock: boolean;
}

export interface ProductPage {
  items: ProductSummary[];
  page: number;
  pageSize: number;
  totalCount: number;
  category: CategoryRef | null;
}

export interface SizeOption {
  label: string;
  sortOrder: number;
}

export interface Variant {
  variantId: string;
  sku: string;
  colorCode: string | null;
  sizeLabel: string | null;
  effectivePrice: string;
  regularPrice: string | null;
  onSale: boolean;
  inStock: boolean;
}

export interface ProductImageEntry {
  /** null = a general image that fits every color. */
  colorCode: string | null;
  url: string | null;
  altText: string;
  isPrimary: boolean;
}

export interface ProductAttribute {
  key: string;
  labelHe: string;
  value: string;
}

export interface ProductDetails {
  productId: string;
  slug: string;
  nameHe: string;
  brand: string | null;
  descriptionHe: string;
  breadcrumb: CategoryRef[];
  colors: ColorOption[];
  sizes: SizeOption[];
  sizeSystem: string | null;
  variants: Variant[];
  images: ProductImageEntry[];
  attributes: ProductAttribute[];
  defaultVariantId: string;
}

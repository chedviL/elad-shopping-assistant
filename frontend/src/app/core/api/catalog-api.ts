import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, shareReplay } from 'rxjs';

import { CategoryTree, ProductDetails, ProductPage } from './catalog.models';

/** The public read-only storefront API of .NET (no AI). Relative URLs: same origin in production, proxied in development. */
@Injectable({ providedIn: 'root' })
export class CatalogApi {
  private readonly http = inject(HttpClient);
  private categories$: Observable<CategoryTree> | null = null;

  /** The category tree changes rarely: one request per page load, shared by every component. */
  categories(): Observable<CategoryTree> {
    this.categories$ ??= this.http.get<CategoryTree>('/api/catalog/categories').pipe(shareReplay({ bufferSize: 1, refCount: false }));
    return this.categories$;
  }

  /** Allows a new attempt after a failed load. */
  resetCategories(): void {
    this.categories$ = null;
  }

  products(options: { category?: string | null; page?: number; pageSize?: number }): Observable<ProductPage> {
    let params = new HttpParams();
    if (options.category) params = params.set('category', options.category);
    if (options.page) params = params.set('page', options.page);
    if (options.pageSize) params = params.set('pageSize', options.pageSize);
    return this.http.get<ProductPage>('/api/catalog/products', { params });
  }

  /** Live product data (prices, stock, fresh signed image URLs) on every call. */
  product(slug: string): Observable<ProductDetails> {
    return this.http.get<ProductDetails>(`/api/catalog/products/${encodeURIComponent(slug)}`);
  }
}

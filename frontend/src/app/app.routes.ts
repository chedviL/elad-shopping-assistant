import { Routes } from '@angular/router';

/** Store pages. Navigation never calls the AI; the advisor lives in the shell and survives every route change. */
export const routes: Routes = [
  { path: '', loadComponent: () => import('./store/home-page').then((m) => m.HomePage), title: 'FORMA · חנות ויועץ קניות' },
  { path: 'catalog', loadComponent: () => import('./store/category-page').then((m) => m.CategoryPage), title: 'כל הקטלוג · FORMA' },
  { path: 'c/:slug', loadComponent: () => import('./store/category-page').then((m) => m.CategoryPage), title: 'FORMA' },
  { path: 'p/:slug', loadComponent: () => import('./store/product-page').then((m) => m.ProductPage), title: 'FORMA' },
  // TEMPORARY Phase 1 diagnostics page (development only; the API refuses these routes elsewhere).
  { path: 'dev/skeleton', loadComponent: () => import('./features/skeleton/skeleton-page').then((m) => m.SkeletonPage) },
  { path: '**', redirectTo: '' },
];

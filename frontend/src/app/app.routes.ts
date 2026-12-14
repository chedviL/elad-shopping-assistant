import { Routes } from '@angular/router';

import { requireSignedIn, requireSignedOut } from './core/auth/auth.guard';

/**
 * Sign-in first: the store and the advisor are for signed-in users only (the server enforces it on every API call; the
 * guards only choose the screen). Store navigation never calls the AI; the advisor lives in the shell and survives every
 * route change.
 */
export const routes: Routes = [
  {
    path: 'login',
    canMatch: [requireSignedOut],
    loadComponent: () => import('./login/login-page').then((m) => m.LoginPage),
    title: 'כניסה · FORMA',
  },
  {
    path: '',
    canMatch: [requireSignedIn],
    loadComponent: () => import('./store/storefront-shell').then((m) => m.StorefrontShell),
    children: [
      { path: '', loadComponent: () => import('./store/home-page').then((m) => m.HomePage), title: 'FORMA · חנות ויועץ קניות' },
      { path: 'catalog', loadComponent: () => import('./store/category-page').then((m) => m.CategoryPage), title: 'כל הקטלוג · FORMA' },
      { path: 'c/:slug', loadComponent: () => import('./store/category-page').then((m) => m.CategoryPage), title: 'FORMA' },
      { path: 'p/:slug', loadComponent: () => import('./store/product-page').then((m) => m.ProductPage), title: 'FORMA' },
      // TEMPORARY Phase 1 diagnostics page (development only; the API refuses these routes elsewhere).
      { path: 'dev/skeleton', loadComponent: () => import('./features/skeleton/skeleton-page').then((m) => m.SkeletonPage) },
      { path: '**', redirectTo: '' },
    ],
  },
  // Signed out and asking for a store page: the guard above did not match, so the sign-in screen.
  { path: '**', redirectTo: 'login' },
];

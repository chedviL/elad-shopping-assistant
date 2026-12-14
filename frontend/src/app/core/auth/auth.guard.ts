import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';

import { AuthStore } from './auth.store';

/** The store and the advisor: signed-in users only (the server enforces it too; this only picks the screen). */
export const requireSignedIn: CanMatchFn = async (_route, segments) => {
  const auth = inject(AuthStore);
  const router = inject(Router);
  if (auth.status() === 'unknown') await auth.check();
  if (auth.isAuthenticated()) return true;
  const path = '/' + segments.map((s) => s.path).join('/');
  return router.createUrlTree(['/login'], path === '/' ? {} : { queryParams: { next: path } });
};

/** The sign-in screen: only when signed out. */
export const requireSignedOut: CanMatchFn = async () => {
  const auth = inject(AuthStore);
  if (auth.status() === 'unknown') await auth.check();
  return auth.isAuthenticated() ? inject(Router).createUrlTree(['/']) : true;
};

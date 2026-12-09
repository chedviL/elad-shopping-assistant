import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    loadComponent: () => import('./features/skeleton/skeleton-page').then((m) => m.SkeletonPage),
  },
  { path: '**', redirectTo: '' },
];

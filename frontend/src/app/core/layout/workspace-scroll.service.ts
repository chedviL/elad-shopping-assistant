import { Injectable, inject, signal } from '@angular/core';
import { NavigationEnd, NavigationStart, Router } from '@angular/router';
import { filter } from 'rxjs';

/**
 * The store scrolls in its own container (the advisor scrolls separately), so the router's window scrolling does not
 * apply. This service remembers the store's position per page, restores it on back/forward, starts new pages at the top
 * and never moves the customer for any other reason.
 */
@Injectable({ providedIn: 'root' })
export class WorkspaceScroll {
  private element: HTMLElement | null = null;
  private readonly router = inject(Router);
  /** The last store listing (home, category, catalog) the customer saw: where "back to the recommendations" goes. */
  readonly lastListing = signal('/');
  private readonly positions = new Map<string, number>();
  private restoreNext = false;
  private pendingAnchor: string | null = null;

  constructor() {
    const router = this.router;
    router.events.pipe(filter((e) => e instanceof NavigationStart)).subscribe((e) => {
      this.positions.set(pathOf(router.url), this.element?.scrollTop ?? 0);
      this.restoreNext = e.navigationTrigger === 'popstate';
    });
    let previous = pathOf(router.url);
    router.events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe((e) => {
      const path = pathOf(e.urlAfterRedirects);
      if (!path.startsWith('/p/')) this.lastListing.set(path);
      const samePage = path === previous;
      previous = path;
      if (samePage && !this.pendingAnchor) return; // e.g. a variant change in the query string
      const target = this.restoreNext ? (this.positions.get(path) ?? 0) : 0;
      // Wait for the new page to render before scrolling.
      requestAnimationFrame(() => requestAnimationFrame(() => this.afterRender(target)));
    });
  }

  register(element: HTMLElement | null): void {
    this.element = element;
  }

  isNearTop(): boolean {
    return (this.element?.scrollTop ?? 0) < 240;
  }

  /** Scrolls the store to an element with this id (now, or right after the next navigation renders). */
  scrollToAnchor(id: string, afterNavigation = false): void {
    if (afterNavigation) {
      this.pendingAnchor = id;
      return;
    }
    this.scrollTo(id);
  }

  /** Brings the customer to the recommendations: on the current listing if there is one, else the last listing. */
  showRecommendations(): void {
    const path = pathOf(this.router.url);
    if (!path.startsWith('/p/') && this.scrollTo('recommendations')) return;
    this.scrollToAnchor('recommendations', true);
    void this.router.navigateByUrl(path.startsWith('/p/') ? this.lastListing() : '/');
  }

  private afterRender(top: number): void {
    if (this.pendingAnchor) {
      const id = this.pendingAnchor;
      this.pendingAnchor = null;
      if (this.scrollTo(id)) return;
    }
    if (this.element) scrollElement(this.element, top, false);
  }

  private scrollTo(id: string): boolean {
    const target = this.element?.querySelector<HTMLElement>(`#${id}`);
    if (!this.element || !target) return false;
    const reduce = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
    const top = target.getBoundingClientRect().top - this.element.getBoundingClientRect().top + this.element.scrollTop - 16;
    scrollElement(this.element, Math.max(top, 0), !reduce);
    return true;
  }
}

function pathOf(url: string): string {
  return url.split(/[?#]/)[0];
}

function scrollElement(el: HTMLElement, top: number, smooth: boolean): void {
  if (typeof el.scrollTo === 'function') el.scrollTo({ top, behavior: smooth ? 'smooth' : 'auto' });
  else el.scrollTop = top;
}

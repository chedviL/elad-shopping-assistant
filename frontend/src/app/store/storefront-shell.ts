import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterNextRender,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';

import { AdvisorPanel } from '../advisor/advisor-panel';
import { ConversationStore } from '../advisor/conversation.store';
import { LayoutService } from '../core/layout/layout.service';
import { WorkspaceScroll } from '../core/layout/workspace-scroll.service';
import { Icon } from '../shared/icon';
import { StoreHeader } from './store-header';

/**
 * The storefront shell (signed-in users only, see app.routes.ts): the store (header + its own scroll area) and the
 * shopping advisor beside it. One advisor
 * instance lives for the whole visit (desktop panel, collapsed rail or mobile sheet are CSS states), so messages, the
 * draft and the conversation's scroll position survive every layout change.
 */
@Component({
  selector: 'app-storefront-shell',
  imports: [RouterOutlet, StoreHeader, AdvisorPanel, Icon],
  template: `
    <a class="skip-link" href="#main" (click)="skipToMain($event)">דילוג לתוכן החנות</a>
    <div
      class="shell"
      [attr.data-mode]="layout.compact() ? 'compact' : layout.mode()"
      [class.is-sheet-open]="layout.compact() && layout.sheetOpen()"
    >
      <div class="shell__store" [attr.inert]="layout.compact() && layout.sheetOpen() ? '' : null">
        <app-store-header />
        <main id="main" class="workspace" #workspace tabindex="-1">
          <div class="workspace__inner">
            <router-outlet />
          </div>
          <footer class="store-footer">
            <span class="wordmark wordmark--small"><span class="wordmark__text">FORMA</span><span class="wordmark__dot"></span></span>
            <span>חנות הדגמה. המוצרים, המחירים והמלאי מגיעים מנתוני הקטלוג של החנות.</span>
          </footer>
        </main>

        @if (readyPill()) {
          <div class="ready-pill enter-rise" role="status">
            <span>ההמלצות מוכנות</span>
            <button type="button" class="ready-pill__go" (click)="showRecommendations()">
              להצגה
              <app-icon name="arrow-left" [size]="16" />
            </button>
            <button type="button" class="ready-pill__close" aria-label="סגירה" (click)="readyPill.set(false)">
              <app-icon name="x" [size]="14" />
            </button>
          </div>
        }

        @if (layout.compact() && !layout.sheetOpen()) {
          <button type="button" class="launcher" (click)="layout.openAdvisor()">
            <span class="advisor__mark advisor__mark--small" aria-hidden="true"><span></span></span>
            <span class="launcher__text">{{ store.isEmpty() ? 'מה מתאים לך היום?' : 'חזרה לשיחה עם היועץ' }}</span>
            @if (store.busy()) {
              <span class="launcher__status">מחפש…</span>
            }
          </button>
        }
      </div>

      @if (!layout.compact() && layout.mode() === 'collapsed') {
        <div class="advisor-rail">
          <button type="button" class="advisor-rail__button" (click)="layout.setMode('open')" aria-label="פתיחת יועץ הקניות">
            <span class="advisor__mark" aria-hidden="true"><span></span></span>
            <span class="advisor-rail__label">יועץ הקניות</span>
            @if (store.busy()) {
              <span class="advisor-rail__busy" aria-label="מחכה לתשובה"></span>
            }
            <app-icon name="panel-open" [size]="18" />
          </button>
        </div>
      }
      <app-advisor-panel class="shell__advisor" [attr.inert]="layout.advisorVisible() ? null : ''" />
    </div>
  `,
  styles: `
    :host {
      display: block;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StorefrontShell {
  protected readonly layout = inject(LayoutService);
  protected readonly store = inject(ConversationStore);
  private readonly scroll = inject(WorkspaceScroll);
  private readonly router = inject(Router);
  private readonly workspace = viewChild.required<ElementRef<HTMLElement>>('workspace');

  /** New recommendations arrived while the customer is elsewhere: tell them, never move them. */
  protected readonly readyPill = signal(false);
  private readonly onProductPage = signal(false);
  protected readonly compactSheet = computed(() => this.layout.compact() && this.layout.sheetOpen());

  constructor() {
    afterNextRender(() => this.scroll.register(this.workspace().nativeElement));
    this.store.restore();

    this.router.events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe((e) => {
      this.onProductPage.set(e.urlAfterRedirects.startsWith('/p/'));
      // The customer moved on (the product page has its own way back to the list): the notice is stale.
      this.readyPill.set(false);
    });

    let seen = this.store.listVersion();
    effect(() => {
      const version = this.store.listVersion();
      if (version === seen) return;
      seen = version;
      untracked(() => {
        const visibleNow = !this.onProductPage() && this.scroll.isNearTop() && !this.compactSheet();
        this.readyPill.set(!visibleNow);
      });
    });
    // Closing the mobile sheet over a listing that already shows the list at the top: nothing to point at.
    effect(() => {
      if (this.compactSheet()) return;
      untracked(() => {
        if (!this.onProductPage() && this.scroll.isNearTop()) this.readyPill.set(false);
      });
    });
    // A new conversation clears the list: nothing is "ready" any more.
    effect(() => {
      if (!this.store.activeList()) untracked(() => this.readyPill.set(false));
    });
    // Escape closes the mobile sheet.
    effect((onCleanup) => {
      if (!this.compactSheet()) return;
      const close = (event: KeyboardEvent) => event.key === 'Escape' && this.layout.closeSheet();
      document.addEventListener('keydown', close);
      onCleanup(() => document.removeEventListener('keydown', close));
    });
  }

  protected showRecommendations(): void {
    this.readyPill.set(false);
    this.scroll.showRecommendations();
  }

  protected skipToMain(event: Event): void {
    event.preventDefault();
    this.workspace().nativeElement.focus();
  }
}

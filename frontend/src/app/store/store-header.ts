import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter } from 'rxjs';

import { AuthStore } from '../core/auth/auth.store';
import { LayoutService } from '../core/layout/layout.service';
import { Icon } from '../shared/icon';
import { CategoryStore } from './category.store';

/**
 * Brand + the server's department tree. Desktop: each department opens a panel of its subcategories on hover or
 * keyboard focus. Compact: a menu sheet. No search box (the advisor is the search) and no cart: nothing fake. The
 * signed-in account (its email) and the sign-out button sit at the end.
 */
@Component({
  selector: 'app-store-header',
  imports: [RouterLink, RouterLinkActive, Icon],
  template: `
    <header class="store-header">
      @if (layout.compact()) {
        <button
          type="button"
          class="icon-button"
          [attr.aria-expanded]="menuOpen()"
          aria-controls="mobile-menu"
          aria-label="מחלקות"
          (click)="menuOpen.set(!menuOpen())"
        >
          <app-icon [name]="menuOpen() ? 'x' : 'menu'" />
        </button>
      }
      <a class="wordmark" routerLink="/" aria-label="FORMA, לדף הבית של החנות">
        <span class="wordmark__text">FORMA</span><span class="wordmark__dot" aria-hidden="true"></span>
      </a>

      @if (!layout.compact()) {
        <nav class="main-nav" aria-label="מחלקות">
          <ul class="main-nav__list">
            @for (root of categories.roots(); track root.slug) {
              <li class="main-nav__item" [class.is-suppressed]="suppressed() === root.slug" (mouseleave)="suppressed.set(null)">
                <a class="main-nav__link" [routerLink]="['/c', root.slug]" routerLinkActive="is-active" (click)="suppressed.set(root.slug)">
                  {{ root.nameHe }}
                </a>
                @if (root.children.length) {
                  <div class="mega" role="group" [attr.aria-label]="root.nameHe">
                    <div class="mega__inner">
                      @for (group of root.children; track group.slug) {
                        <div class="mega__col">
                          <a class="mega__head" [routerLink]="['/c', group.slug]" (click)="suppressed.set(root.slug)">{{ group.nameHe }}</a>
                          @for (leaf of group.children; track leaf.slug) {
                            <a class="mega__link" [routerLink]="['/c', leaf.slug]" (click)="suppressed.set(root.slug)">{{ leaf.nameHe }}</a>
                          }
                        </div>
                      }
                      <a class="mega__all" [routerLink]="['/c', root.slug]" (click)="suppressed.set(root.slug)">
                        לכל ה{{ root.nameHe }} <span class="mega__count">({{ root.productCount }})</span>
                        <app-icon name="arrow-left" [size]="16" />
                      </a>
                    </div>
                  </div>
                }
              </li>
            }
          </ul>
        </nav>
      }

      @if (auth.user(); as user) {
        <div class="account">
          <span class="account__email" dir="ltr" [attr.title]="user.email">
            <app-icon name="user" [size]="16" />
            @if (!layout.compact()) {
              {{ user.email }}
            }
          </span>
          <button
            type="button"
            class="btn btn--ghost btn--sm"
            [attr.aria-label]="'יציאה מהחשבון ' + user.email"
            [disabled]="auth.signingOut()"
            (click)="auth.logout()"
          >
            <app-icon name="logout" [size]="16" />
            יציאה
          </button>
        </div>
      }
    </header>

    @if (layout.compact() && menuOpen()) {
      <nav id="mobile-menu" class="mobile-menu enter-fade" aria-label="מחלקות">
        <a class="mobile-menu__link" routerLink="/catalog">כל הקטלוג</a>
        @for (root of categories.roots(); track root.slug) {
          <details class="mobile-menu__group">
            <summary>
              {{ root.nameHe }}
              <app-icon name="chevron-down" [size]="18" />
            </summary>
            <a class="mobile-menu__link mobile-menu__link--sub" [routerLink]="['/c', root.slug]">לכל ה{{ root.nameHe }}</a>
            @for (group of root.children; track group.slug) {
              <a class="mobile-menu__link mobile-menu__link--sub" [routerLink]="['/c', group.slug]">{{ group.nameHe }}</a>
            }
          </details>
        }
      </nav>
    }
  `,
  styles: `
    .account {
      margin-inline-start: auto;
      display: flex;
      align-items: center;
      gap: 6px;
      min-width: 0;
    }
    .account__email {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      color: var(--text-2);
      font-size: 0.875rem;
      max-width: 220px;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StoreHeader {
  protected readonly auth = inject(AuthStore);
  protected readonly categories = inject(CategoryStore);
  protected readonly layout = inject(LayoutService);
  protected readonly menuOpen = signal(false);
  /** The department whose panel was just used: keep it closed until the pointer leaves. */
  protected readonly suppressed = signal<string | null>(null);

  constructor() {
    this.categories.load();
    inject(Router)
      .events.pipe(filter((e) => e instanceof NavigationEnd))
      .subscribe(() => this.menuOpen.set(false));
  }
}

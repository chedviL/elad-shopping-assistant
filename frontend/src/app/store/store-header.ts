import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter } from 'rxjs';

import { AuthStore } from '../core/auth/auth.store';
import { LayoutService } from '../core/layout/layout.service';
import { Icon } from '../shared/icon';
import { CategoryStore } from './category.store';

/** The pointer must rest this long on a department before its menu opens (a pass on the way elsewhere opens nothing). */
const OPEN_DELAY_MS = 180;
/** Leaving the department and its menu closes it after this grace (crossing a small gap never closes it). */
const CLOSE_DELAY_MS = 240;

/**
 * Brand + the server's department tree. Desktop: every department is a link, and a compact menu of its categories opens
 * on purpose: hover intent (a short rest), the arrow button next to the name (click, Enter, Space, ArrowDown), and it
 * closes on leaving, on Escape (focus goes back to the button), on a click outside, after choosing, and on any
 * navigation. It never covers the whole store, never blocks scrolling and never shifts the layout. Compact: a menu sheet.
 * No search box (the advisor is the search) and no cart: nothing fake. The signed-in account (its email) and the
 * sign-out button sit at the end.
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
        <span class="wordmark__text">FORMA</span
        ><span class="wordmark__dot" aria-hidden="true"></span>
      </a>

      @if (!layout.compact()) {
        <nav class="main-nav" aria-label="מחלקות">
          <ul class="main-nav__list">
            @for (root of categories.roots(); track root.slug) {
              <li
                class="main-nav__item"
                [class.is-open]="open() === root.slug"
                (pointerenter)="pointerEnter($event, root.slug, root.children.length > 0)"
                (pointerleave)="pointerLeave($event)"
                (focusout)="focusOut($event)"
                (keydown)="onKeydown($event, root.slug)"
              >
                <a
                  class="main-nav__link"
                  [routerLink]="['/c', root.slug]"
                  routerLinkActive="is-active"
                  >{{ root.nameHe }}</a
                >
                @if (root.children.length) {
                  <button
                    type="button"
                    class="main-nav__toggle"
                    [attr.aria-expanded]="open() === root.slug"
                    [attr.aria-controls]="'menu-' + root.slug"
                    [attr.aria-label]="'הקטגוריות של ' + root.nameHe"
                    (click)="toggle(root.slug)"
                  >
                    <app-icon
                      name="chevron-down"
                      [size]="14"
                      [class.is-flipped]="open() === root.slug"
                    />
                  </button>
                  @if (open() === root.slug) {
                    <div
                      class="nav-menu"
                      [class.nav-menu--flip]="flip()"
                      [id]="'menu-' + root.slug"
                      role="group"
                      [attr.aria-label]="root.nameHe"
                    >
                      <div class="nav-menu__cols" [style.--cols]="columnsOf(root.children.length)">
                        @for (group of root.children; track group.slug) {
                          <div class="nav-menu__col">
                            <a
                              class="nav-menu__head"
                              [routerLink]="['/c', group.slug]"
                              (click)="close()"
                            >
                              {{ group.nameHe }}
                              <span class="nav-menu__count">{{ group.productCount }}</span>
                            </a>
                            @for (leaf of group.children; track leaf.slug) {
                              <a
                                class="nav-menu__link"
                                [routerLink]="['/c', leaf.slug]"
                                (click)="close()"
                                >{{ leaf.nameHe }}</a
                              >
                            }
                          </div>
                        }
                      </div>
                      <a class="nav-menu__all" [routerLink]="['/c', root.slug]" (click)="close()">
                        לכל ה{{ root.nameHe }}
                        <app-icon name="arrow-left" [size]="15" />
                        <span class="nav-menu__count">{{ root.productCount }} פריטים</span>
                      </a>
                    </div>
                  }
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
      <nav id="mobile-menu" class="mobile-menu" aria-label="מחלקות">
        <a class="mobile-menu__link" routerLink="/catalog">כל הקטלוג</a>
        @for (root of categories.roots(); track root.slug) {
          <details class="mobile-menu__group">
            <summary>
              {{ root.nameHe }}
              <app-icon name="chevron-down" [size]="18" />
            </summary>
            <a class="mobile-menu__link mobile-menu__link--sub" [routerLink]="['/c', root.slug]"
              >לכל ה{{ root.nameHe }}</a
            >
            @for (group of root.children; track group.slug) {
              <a
                class="mobile-menu__link mobile-menu__link--sub"
                [routerLink]="['/c', group.slug]"
                >{{ group.nameHe }}</a
              >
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
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly menuOpen = signal(false);
  /** The department whose menu is open (desktop). */
  protected readonly open = signal<string | null>(null);
  /** The menu would leave the store on the far side: align it to the other edge of its department. */
  protected readonly flip = signal(false);
  private openTimer: ReturnType<typeof setTimeout> | null = null;
  private closeTimer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    this.categories.load();
    const router = inject(Router);
    router.events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe(() => {
      this.menuOpen.set(false);
      this.close();
    });

    // While a menu is open: a click anywhere else closes it; so does Escape (on the page, not only inside the menu).
    effect((onCleanup) => {
      if (!this.open() && !this.menuOpen()) return;
      const outside = (event: PointerEvent) => {
        if (!this.host.nativeElement.contains(event.target as Node))
          untracked(() => this.dismiss(false));
      };
      const escape = (event: KeyboardEvent) => {
        if (event.key === 'Escape') untracked(() => this.dismiss(true));
      };
      document.addEventListener('pointerdown', outside, true);
      document.addEventListener('keydown', escape);
      onCleanup(() => {
        document.removeEventListener('pointerdown', outside, true);
        document.removeEventListener('keydown', escape);
      });
    });
    inject(DestroyRef).onDestroy(() => this.clearTimers());
  }

  protected columnsOf(groups: number): number {
    return groups > 4 ? 3 : groups > 1 ? 2 : 1;
  }

  protected pointerEnter(event: PointerEvent, slug: string, hasMenu: boolean): void {
    if (event.pointerType !== 'mouse') return; // touch and pen use the button
    this.clearTimers();
    if (!hasMenu) {
      if (this.open()) this.closeTimer = setTimeout(() => this.close(), CLOSE_DELAY_MS);
      return;
    }
    if (this.open()) {
      if (this.open() !== slug) this.show(slug); // moving along the bar with a menu open: follow at once
      return;
    }
    this.openTimer = setTimeout(() => this.show(slug), OPEN_DELAY_MS);
  }

  protected pointerLeave(event: PointerEvent): void {
    if (event.pointerType !== 'mouse') return;
    if (this.openTimer) clearTimeout(this.openTimer);
    this.openTimer = null;
    if (this.open()) this.closeTimer = setTimeout(() => this.close(), CLOSE_DELAY_MS);
  }

  protected toggle(slug: string): void {
    this.clearTimers();
    if (this.open() === slug) this.close();
    else this.show(slug);
  }

  /** Keyboard focus leaving the department and its menu closes it. */
  protected focusOut(event: FocusEvent): void {
    const item = event.currentTarget as HTMLElement;
    const next = event.relatedTarget as Node | null;
    if (next && item.contains(next)) return;
    if (next && item.classList.contains('is-open')) this.close();
  }

  /** ArrowDown opens and enters the menu; inside it the arrows move between its links. */
  protected onKeydown(event: KeyboardEvent, slug: string): void {
    if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return;
    const item = event.currentTarget as HTMLElement;
    const links = () => [...item.querySelectorAll<HTMLElement>('.nav-menu a')];
    const list = links();
    const index = list.indexOf(document.activeElement as HTMLElement);
    if (index < 0) {
      if (event.key !== 'ArrowDown' || !item.querySelector('.main-nav__toggle')) return;
      event.preventDefault();
      this.clearTimers();
      this.show(slug);
      requestAnimationFrame(() => links()[0]?.focus());
      return;
    }
    event.preventDefault();
    const next =
      event.key === 'ArrowDown'
        ? (index + 1) % list.length
        : (index - 1 + list.length) % list.length;
    list[next]?.focus();
  }

  protected close(): void {
    this.clearTimers();
    this.open.set(null);
    this.flip.set(false);
  }

  private show(slug: string): void {
    this.flip.set(false);
    this.open.set(slug);
    requestAnimationFrame(() => {
      const menu = this.host.nativeElement.querySelector<HTMLElement>('.nav-menu');
      const store = this.host.nativeElement.closest('.shell__store') ?? document.body;
      if (!menu) return;
      const bounds = store.getBoundingClientRect();
      const rect = menu.getBoundingClientRect();
      this.flip.set(rect.left < bounds.left + 12 || rect.right > bounds.right - 12);
    });
  }

  private dismiss(restoreFocus: boolean): void {
    const slug = this.open();
    const mobile = this.menuOpen();
    this.close();
    this.menuOpen.set(false);
    if (!restoreFocus) return;
    const target = slug
      ? `[aria-controls="menu-${slug}"]`
      : mobile
        ? '[aria-controls="mobile-menu"]'
        : null;
    if (target) this.host.nativeElement.querySelector<HTMLElement>(target)?.focus();
  }

  private clearTimers(): void {
    if (this.openTimer) clearTimeout(this.openTimer);
    if (this.closeTimer) clearTimeout(this.closeTimer);
    this.openTimer = this.closeTimer = null;
  }
}

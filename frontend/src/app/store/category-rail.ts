import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';

import { Icon } from '../shared/icon';
import { ProductImage } from '../shared/product-image';
import { CategoryCovers } from './category-covers';

/** Pixels per second of the automatic drift: slow enough to read and pick a card while it moves. */
const DRIFT_PX_PER_S = 22;
/** After the customer moves the rail themselves, the drift waits this long before it resumes. */
const RESUME_AFTER_MS = 5000;

/**
 * The front page's category carousel: real category names and counts, each with a real product photo. It drifts slowly
 * in reading direction and loops without a jump (the list is rendered twice; the copy is hidden from assistive
 * technology and from the keyboard, and the scroll position wraps by exactly one copy's width, which looks the same).
 * It stops on hover, on keyboard focus, while dragged, when off screen, when the tab is hidden, after a manual move
 * (for a while), with the pause button, and always under prefers-reduced-motion. Arrows, mouse drag and touch scroll
 * all work; it is a native scroll area, so wheel and trackpad work too.
 */
@Component({
  selector: 'app-category-rail',
  imports: [RouterLink, Icon, ProductImage],
  template: `
    <section class="rail" aria-labelledby="rail-title" aria-roledescription="קרוסלה">
      <header class="rail__head">
        <div>
          <p class="eyebrow eyebrow--brand">לגלות לפי קטגוריה</p>
          <h2 id="rail-title" class="section-title">מה מחפשים היום?</h2>
        </div>
        <div class="rail__controls">
          @if (!reducedMotion) {
            <button
              type="button"
              class="rail__button"
              [attr.aria-pressed]="userPaused()"
              [attr.aria-label]="userPaused() ? 'הפעלת התנועה האוטומטית' : 'עצירת התנועה האוטומטית'"
              [attr.data-tip]="userPaused() ? 'הפעלה' : 'עצירה'"
              (click)="userPaused.set(!userPaused())"
            >
              <app-icon [name]="userPaused() ? 'play' : 'pause'" [size]="14" />
            </button>
          }
          <button
            type="button"
            class="rail__button"
            aria-label="הקטגוריות הקודמות"
            data-tip="הקודם"
            (click)="step(-1)"
          >
            <app-icon name="chevron-right" [size]="18" />
          </button>
          <button
            type="button"
            class="rail__button"
            aria-label="הקטגוריות הבאות"
            data-tip="הבא"
            (click)="step(1)"
          >
            <app-icon name="chevron-left" [size]="18" />
          </button>
        </div>
      </header>

      <div
        #viewport
        class="rail__viewport"
        [class.is-dragging]="dragging()"
        (mouseenter)="hovered.set(true)"
        (mouseleave)="hovered.set(false)"
        (focusin)="focused.set(true)"
        (focusout)="focused.set(false)"
        (pointerdown)="dragStart($event)"
        (wheel)="manualMove()"
        (touchstart)="manualMove()"
        (click)="swallowClickAfterDrag($event)"
      >
        <ul class="rail__track">
          @for (copy of copies(); track copy) {
            @for (c of covers.covers(); track c.node.slug; let i = $index) {
              <li
                class="rail__item"
                [style.--i]="i"
                [attr.aria-hidden]="copy === 1 ? 'true' : null"
                [attr.inert]="copy === 1 ? '' : null"
              >
                <a
                  class="cat-card"
                  [routerLink]="['/c', c.node.slug]"
                  draggable="false"
                  [attr.aria-label]="
                    c.node.nameHe + ', ' + c.root.nameHe + ', ' + c.node.productCount + ' פריטים'
                  "
                >
                  <span class="cat-card__media">
                    @if (c.product; as p) {
                      <app-product-image
                        [image]="p.variant.image"
                        [fallbackAlt]="''"
                        (expired)="covers.imageExpired()"
                      />
                    } @else {
                      <span class="skeleton cat-card__skeleton"></span>
                    }
                    <span class="cat-card__dept">{{ c.root.nameHe }}</span>
                  </span>
                  <span class="cat-card__name">{{ c.node.nameHe }}</span>
                  <span class="cat-card__count">{{ c.node.productCount }} פריטים</span>
                </a>
              </li>
            }
          }
        </ul>
      </div>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CategoryRail {
  protected readonly covers = inject(CategoryCovers);
  private readonly viewport = viewChild.required<ElementRef<HTMLElement>>('viewport');

  protected readonly reducedMotion =
    typeof window !== 'undefined' &&
    !!window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
  protected readonly userPaused = signal(this.reducedMotion);
  protected readonly hovered = signal(false);
  protected readonly focused = signal(false);
  protected readonly dragging = signal(false);
  private readonly visible = signal(false);
  private resumeAt = 0;
  /** Two copies only when there is something to loop over (the second is a visual twin, never focusable). */
  protected readonly copies = computed(() => (this.covers.covers().length > 2 ? [0, 1] : [0]));
  private readonly running = computed(
    () =>
      !this.userPaused() &&
      !this.hovered() &&
      !this.focused() &&
      !this.dragging() &&
      this.visible(),
  );

  private drag: { x: number; left: number; moved: boolean; id: number } | null = null;
  private suppressClick = false;
  /** Sub-pixel drift accumulates here: scrollLeft only keeps whole pixels in some browsers. */
  private position = 0;

  constructor() {
    const destroyRef = inject(DestroyRef);
    afterNextRender(() => {
      const el = this.viewport().nativeElement;
      let frame = 0;
      let last = performance.now();
      const tick = (now: number) => {
        const dt = Math.min(now - last, 64);
        last = now;
        if (this.running() && now > this.resumeAt && !document.hidden) {
          const actual = this.offset(el);
          if (Math.abs(actual - this.position) > 2) this.position = actual; // moved by the customer meanwhile
          this.position = this.wrap(el, this.position + (DRIFT_PX_PER_S * dt) / 1000);
          this.setOffset(el, this.position);
        } else {
          this.position = this.offset(el);
        }
        frame = requestAnimationFrame(tick);
      };
      frame = requestAnimationFrame(tick);
      const io =
        typeof IntersectionObserver === 'undefined'
          ? null
          : new IntersectionObserver(([entry]) => this.visible.set(entry.isIntersecting), {
              threshold: 0.2,
            });
      if (io) io.observe(el);
      else this.visible.set(true);
      const onScroll = () => {
        if (!this.drag) this.setOffsetIfWrapped(el);
      };
      el.addEventListener('scroll', onScroll, { passive: true });
      destroyRef.onDestroy(() => {
        cancelAnimationFrame(frame);
        io?.disconnect();
        el.removeEventListener('scroll', onScroll);
      });
    });
  }

  /** One card further (1) or back (-1), smoothly, wrapping invisibly at the ends. */
  protected step(direction: 1 | -1): void {
    const el = this.viewport().nativeElement;
    this.manualMove();
    const card = el.querySelector<HTMLElement>('.rail__item');
    const stepPx = card ? card.getBoundingClientRect().width + 16 : 240;
    const set = this.setWidth(el);
    let from = this.offset(el);
    if (set > 0) {
      if (direction > 0 && from + stepPx > set) from -= set;
      if (direction < 0 && from - stepPx < 0) from += set;
      this.setOffset(el, from);
    }
    const target = from + direction * stepPx;
    const reduce = this.reducedMotion;
    el.scrollTo({ left: this.toScrollLeft(el, target), behavior: reduce ? 'auto' : 'smooth' });
  }

  protected manualMove(): void {
    this.resumeAt = performance.now() + RESUME_AFTER_MS;
  }

  protected dragStart(event: PointerEvent): void {
    if (event.pointerType !== 'mouse' || event.button !== 0) return;
    const el = this.viewport().nativeElement;
    this.drag = { x: event.clientX, left: this.offset(el), moved: false, id: event.pointerId };
    const move = (e: PointerEvent) => {
      if (!this.drag) return;
      const dx = e.clientX - this.drag.x;
      if (!this.drag.moved && Math.abs(dx) < 6) return;
      if (!this.drag.moved) {
        this.drag.moved = true;
        this.dragging.set(true);
        el.setPointerCapture(this.drag.id);
      }
      // RTL: content moves with the pointer; dragging right reveals what comes next (to the left).
      this.setOffset(el, this.wrap(el, this.drag.left + dx));
    };
    const up = () => {
      if (this.drag?.moved) this.suppressClick = true;
      this.drag = null;
      this.dragging.set(false);
      this.manualMove();
      el.removeEventListener('pointermove', move);
      el.removeEventListener('pointerup', up);
      el.removeEventListener('pointercancel', up);
    };
    el.addEventListener('pointermove', move);
    el.addEventListener('pointerup', up);
    el.addEventListener('pointercancel', up);
  }

  protected swallowClickAfterDrag(event: MouseEvent): void {
    if (!this.suppressClick) return;
    this.suppressClick = false;
    event.preventDefault();
    event.stopPropagation();
  }

  /** Width of one copy of the list (cards + gaps): wrapping by it is invisible. */
  private setWidth(el: HTMLElement): number {
    const count = this.covers.covers().length;
    if (this.copies().length < 2) return 0;
    const items = el.querySelectorAll<HTMLElement>('.rail__item');
    const first = items[0];
    const twin = items[count];
    return first && twin ? Math.abs(twin.offsetLeft - first.offsetLeft) : 0;
  }

  private wrap(el: HTMLElement, offset: number): number {
    const set = this.setWidth(el);
    if (set <= 0) return Math.max(offset, 0);
    return ((offset % set) + set) % set;
  }

  private setOffsetIfWrapped(el: HTMLElement): void {
    const set = this.setWidth(el);
    const offset = this.offset(el);
    if (set > 0 && offset >= set) this.setOffset(el, offset - set);
  }

  /** Distance scrolled in reading direction (RTL: scrollLeft runs from 0 down to negative values). */
  private offset(el: HTMLElement): number {
    return Math.abs(el.scrollLeft);
  }

  private setOffset(el: HTMLElement, offset: number): void {
    el.scrollLeft = this.toScrollLeft(el, offset);
  }

  private rtl: boolean | null = null;

  private toScrollLeft(el: HTMLElement, offset: number): number {
    this.rtl ??= getComputedStyle(el).direction === 'rtl';
    return this.rtl ? -offset : offset;
  }
}

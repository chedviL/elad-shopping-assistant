import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** One consistent line-icon family (shapes from Lucide, ISC license), drawn in the template: no icon font or package. */
export type IconName =
  | 'arrow-left'
  | 'arrow-right'
  | 'arrow-up'
  | 'chevron-down'
  | 'chevron-left'
  | 'chevron-right'
  | 'x'
  | 'plus'
  | 'stop'
  | 'retry'
  | 'panel-close'
  | 'panel-open'
  | 'expand'
  | 'shrink'
  | 'chat'
  | 'alert'
  | 'info'
  | 'check'
  | 'menu'
  | 'bag'
  | 'grid'
  | 'image'
  | 'history'
  | 'arrow-down'
  | 'pause'
  | 'play'
  | 'ruler'
  | 'tag'
  | 'sparkles'
  | 'calendar'
  | 'briefcase'
  | 'snowflake'
  | 'target'
  | 'shirt'
  | 'eye'
  | 'eye-off'
  | 'user'
  | 'log-out'
  | 'trash'
  | 'lock'
  | 'mail';

@Component({
  selector: 'app-icon',
  template: `<svg
    xmlns="http://www.w3.org/2000/svg"
    viewBox="0 0 24 24"
    fill="none"
    stroke="currentColor"
    [attr.stroke-width]="stroke()"
    stroke-linecap="round"
    stroke-linejoin="round"
    [attr.width]="size()"
    [attr.height]="size()"
    aria-hidden="true"
    focusable="false"
  >
    @switch (name()) {
      @case ('arrow-left') {
        <svg:path d="m12 19-7-7 7-7" />
        <svg:path d="M19 12H5" />
      }
      @case ('arrow-right') {
        <svg:path d="M5 12h14" />
        <svg:path d="m12 5 7 7-7 7" />
      }
      @case ('arrow-up') {
        <svg:path d="m5 12 7-7 7 7" />
        <svg:path d="M12 19V5" />
      }
      @case ('chevron-down') {
        <svg:path d="m6 9 6 6 6-6" />
      }
      @case ('chevron-left') {
        <svg:path d="m15 18-6-6 6-6" />
      }
      @case ('chevron-right') {
        <svg:path d="m9 18 6-6-6-6" />
      }
      @case ('x') {
        <svg:path d="M18 6 6 18" />
        <svg:path d="m6 6 12 12" />
      }
      @case ('plus') {
        <svg:path d="M5 12h14" />
        <svg:path d="M12 5v14" />
      }
      @case ('stop') {
        <svg:rect width="10" height="10" x="7" y="7" rx="1.5" fill="currentColor" stroke="none" />
      }
      @case ('retry') {
        <svg:path d="M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8" />
        <svg:path d="M3 3v5h5" />
      }
      @case ('panel-close') {
        <svg:rect width="18" height="18" x="3" y="3" rx="2" />
        <svg:path d="M15 3v18" />
        <svg:path d="m8 9 3 3-3 3" />
      }
      @case ('panel-open') {
        <svg:rect width="18" height="18" x="3" y="3" rx="2" />
        <svg:path d="M15 3v18" />
        <svg:path d="m10 15-3-3 3-3" />
      }
      @case ('expand') {
        <svg:path d="M15 3h6v6" />
        <svg:path d="M9 21H3v-6" />
        <svg:path d="m21 3-7 7" />
        <svg:path d="m3 21 7-7" />
      }
      @case ('shrink') {
        <svg:path d="M4 14h6v6" />
        <svg:path d="M20 10h-6V4" />
        <svg:path d="m14 10 7-7" />
        <svg:path d="m3 21 7-7" />
      }
      @case ('chat') {
        <svg:path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z" />
      }
      @case ('alert') {
        <svg:circle cx="12" cy="12" r="10" />
        <svg:path d="M12 8v4" />
        <svg:path d="M12 16h.01" />
      }
      @case ('info') {
        <svg:circle cx="12" cy="12" r="10" />
        <svg:path d="M12 16v-4" />
        <svg:path d="M12 8h.01" />
      }
      @case ('check') {
        <svg:path d="M20 6 9 17l-5-5" />
      }
      @case ('menu') {
        <svg:path d="M4 6h16" />
        <svg:path d="M4 12h16" />
        <svg:path d="M4 18h16" />
      }
      @case ('bag') {
        <svg:path d="M6 2 3 6v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2V6l-3-4Z" />
        <svg:path d="M3 6h18" />
        <svg:path d="M16 10a4 4 0 0 1-8 0" />
      }
      @case ('grid') {
        <svg:rect width="7" height="7" x="3" y="3" rx="1" />
        <svg:rect width="7" height="7" x="14" y="3" rx="1" />
        <svg:rect width="7" height="7" x="14" y="14" rx="1" />
        <svg:rect width="7" height="7" x="3" y="14" rx="1" />
      }
      @case ('image') {
        <svg:rect width="18" height="18" x="3" y="3" rx="2" />
        <svg:circle cx="9" cy="9" r="2" />
        <svg:path d="m21 15-3.09-3.09a2 2 0 0 0-2.82 0L6 21" />
      }
      @case ('history') {
        <svg:path d="M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8" />
        <svg:path d="M3 3v5h5" />
        <svg:path d="M12 7v5l4 2" />
      }
      @case ('arrow-down') {
        <svg:path d="M12 5v14" />
        <svg:path d="m19 12-7 7-7-7" />
      }
      @case ('pause') {
        <svg:rect x="14" y="4" width="4" height="16" rx="1" />
        <svg:rect x="6" y="4" width="4" height="16" rx="1" />
      }
      @case ('play') {
        <svg:path d="M6 3 20 12 6 21Z" />
      }
      @case ('ruler') {
        <svg:path
          d="M21.3 15.3a2.4 2.4 0 0 1 0 3.4l-2.6 2.6a2.4 2.4 0 0 1-3.4 0L2.7 8.7a2.41 2.41 0 0 1 0-3.4l2.6-2.6a2.41 2.41 0 0 1 3.4 0Z"
        />
        <svg:path d="m14.5 12.5 2-2" />
        <svg:path d="m11.5 9.5 2-2" />
        <svg:path d="m8.5 6.5 2-2" />
        <svg:path d="m17.5 15.5 2-2" />
      }
      @case ('tag') {
        <svg:path
          d="M12.586 2.586A2 2 0 0 0 11.172 2H4a2 2 0 0 0-2 2v7.172a2 2 0 0 0 .586 1.414l8.704 8.704a2.426 2.426 0 0 0 3.42 0l6.58-6.58a2.426 2.426 0 0 0 0-3.42z"
        />
        <svg:circle cx="7.5" cy="7.5" r=".5" fill="currentColor" />
      }
      @case ('sparkles') {
        <svg:path
          d="M9.937 15.5A2 2 0 0 0 8.5 14.063l-6.135-1.582a.5.5 0 0 1 0-.962L8.5 9.936A2 2 0 0 0 9.937 8.5l1.582-6.135a.5.5 0 0 1 .963 0L14.063 8.5A2 2 0 0 0 15.5 9.937l6.135 1.581a.5.5 0 0 1 0 .964L15.5 14.063a2 2 0 0 0-1.437 1.437l-1.582 6.135a.5.5 0 0 1-.963 0z"
        />
      }
      @case ('calendar') {
        <svg:path d="M8 2v4" />
        <svg:path d="M16 2v4" />
        <svg:rect width="18" height="18" x="3" y="4" rx="2" />
        <svg:path d="M3 10h18" />
      }
      @case ('briefcase') {
        <svg:path d="M16 20V4a2 2 0 0 0-2-2h-4a2 2 0 0 0-2 2v16" />
        <svg:rect width="20" height="14" x="2" y="6" rx="2" />
      }
      @case ('snowflake') {
        <svg:path d="m10 20-1.25-2.5L6 18" />
        <svg:path d="M10 4 8.75 6.5 6 6" />
        <svg:path d="m14 20 1.25-2.5L18 18" />
        <svg:path d="m14 4 1.25 2.5L18 6" />
        <svg:path d="m17 21-3-6h-4" />
        <svg:path d="m17 3-3 6 1.5 3" />
        <svg:path d="M2 12h6.5L10 9" />
        <svg:path d="m20 10-1.5 2 1.5 2" />
        <svg:path d="M22 12h-6.5L14 15" />
        <svg:path d="m4 10 1.5 2L4 14" />
        <svg:path d="m7 21 3-6-1.5-3" />
        <svg:path d="m7 3 3 6h4" />
      }
      @case ('target') {
        <svg:circle cx="12" cy="12" r="10" />
        <svg:circle cx="12" cy="12" r="6" />
        <svg:circle cx="12" cy="12" r="2" />
      }
      @case ('shirt') {
        <svg:path
          d="M20.38 3.46 16 2a4 4 0 0 1-8 0L3.62 3.46a2 2 0 0 0-1.34 2.23l.58 3.47a1 1 0 0 0 .99.84H6v10c0 1.1.9 2 2 2h8a2 2 0 0 0 2-2V10h2.15a1 1 0 0 0 .99-.84l.58-3.47a2 2 0 0 0-1.34-2.23z"
        />
      }
      @case ('eye') {
        <svg:path
          d="M2.062 12.348a1 1 0 0 1 0-.696 10.75 10.75 0 0 1 19.876 0 1 1 0 0 1 0 .696 10.75 10.75 0 0 1-19.876 0"
        />
        <svg:circle cx="12" cy="12" r="3" />
      }
      @case ('eye-off') {
        <svg:path
          d="M10.733 5.076a10.744 10.744 0 0 1 11.205 6.575 1 1 0 0 1 0 .696 10.747 10.747 0 0 1-1.444 2.49"
        />
        <svg:path d="M14.084 14.158a3 3 0 0 1-4.242-4.242" />
        <svg:path
          d="M17.479 17.499a10.75 10.75 0 0 1-15.417-5.151 1 1 0 0 1 0-.696 10.75 10.75 0 0 1 4.446-5.143"
        />
        <svg:path d="m2 2 20 20" />
      }
      @case ('user') {
        <svg:path d="M19 21v-2a4 4 0 0 0-4-4H9a4 4 0 0 0-4 4v2" />
        <svg:circle cx="12" cy="7" r="4" />
      }
      @case ('log-out') {
        <svg:path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4" />
        <svg:path d="m16 17 5-5-5-5" />
        <svg:path d="M21 12H9" />
      }
      @case ('trash') {
        <svg:path d="M3 6h18" />
        <svg:path d="M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6" />
        <svg:path d="M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2" />
      }
      @case ('lock') {
        <svg:rect width="18" height="11" x="3" y="11" rx="2" ry="2" />
        <svg:path d="M7 11V7a5 5 0 0 1 10 0v4" />
      }
      @case ('mail') {
        <svg:rect width="20" height="16" x="2" y="4" rx="2" />
        <svg:path d="m22 7-8.97 5.7a1.94 1.94 0 0 1-2.06 0L2 7" />
      }
    }
  </svg>`,
  styles: `
    :host {
      display: inline-flex;
      flex: none;
      line-height: 0;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Icon {
  readonly name = input.required<IconName>();
  readonly size = input(20);
  readonly stroke = input(1.75);
}

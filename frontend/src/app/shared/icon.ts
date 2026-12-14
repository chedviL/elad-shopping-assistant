import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** One consistent line-icon family (shapes from Lucide, ISC license), drawn in the template: no icon font or package. */
export type IconName = 'arrow-left' | 'arrow-right' | 'arrow-up' | 'chevron-down' | 'chevron-left' | 'chevron-right' | 'x' | 'plus' | 'stop' | 'retry' | 'panel-close' | 'panel-open' | 'expand' | 'shrink' | 'chat' | 'alert' | 'info' | 'check' | 'menu' | 'bag' | 'grid' | 'image' | 'history' | 'trash' | 'user' | 'logout' | 'eye' | 'eye-off';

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
        <svg:path d="m12 19-7-7 7-7"/><svg:path d="M19 12H5"/>
      }
      @case ('arrow-right') {
        <svg:path d="M5 12h14"/><svg:path d="m12 5 7 7-7 7"/>
      }
      @case ('arrow-up') {
        <svg:path d="m5 12 7-7 7 7"/><svg:path d="M12 19V5"/>
      }
      @case ('chevron-down') {
        <svg:path d="m6 9 6 6 6-6"/>
      }
      @case ('chevron-left') {
        <svg:path d="m15 18-6-6 6-6"/>
      }
      @case ('chevron-right') {
        <svg:path d="m9 18 6-6-6-6"/>
      }
      @case ('x') {
        <svg:path d="M18 6 6 18"/><svg:path d="m6 6 12 12"/>
      }
      @case ('plus') {
        <svg:path d="M5 12h14"/><svg:path d="M12 5v14"/>
      }
      @case ('stop') {
        <svg:rect width="10" height="10" x="7" y="7" rx="1.5" fill="currentColor" stroke="none"/>
      }
      @case ('retry') {
        <svg:path d="M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8"/><svg:path d="M3 3v5h5"/>
      }
      @case ('panel-close') {
        <svg:rect width="18" height="18" x="3" y="3" rx="2"/><svg:path d="M15 3v18"/><svg:path d="m8 9 3 3-3 3"/>
      }
      @case ('panel-open') {
        <svg:rect width="18" height="18" x="3" y="3" rx="2"/><svg:path d="M15 3v18"/><svg:path d="m10 15-3-3 3-3"/>
      }
      @case ('expand') {
        <svg:path d="M15 3h6v6"/><svg:path d="M9 21H3v-6"/><svg:path d="m21 3-7 7"/><svg:path d="m3 21 7-7"/>
      }
      @case ('shrink') {
        <svg:path d="M4 14h6v6"/><svg:path d="M20 10h-6V4"/><svg:path d="m14 10 7-7"/><svg:path d="m3 21 7-7"/>
      }
      @case ('chat') {
        <svg:path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z"/>
      }
      @case ('alert') {
        <svg:circle cx="12" cy="12" r="10"/><svg:path d="M12 8v4"/><svg:path d="M12 16h.01"/>
      }
      @case ('info') {
        <svg:circle cx="12" cy="12" r="10"/><svg:path d="M12 16v-4"/><svg:path d="M12 8h.01"/>
      }
      @case ('history') {
        <svg:path d="M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8"/><svg:path d="M3 3v5h5"/><svg:path d="M12 7v5l4 2"/>
      }
      @case ('trash') {
        <svg:path d="M3 6h18"/><svg:path d="M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6"/><svg:path d="M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2"/>
      }
      @case ('user') {
        <svg:path d="M19 21v-2a4 4 0 0 0-4-4H9a4 4 0 0 0-4 4v2"/><svg:circle cx="12" cy="7" r="4"/>
      }
      @case ('logout') {
        <svg:path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4"/><svg:path d="m16 17 5-5-5-5"/><svg:path d="M21 12H9"/>
      }
      @case ('eye') {
        <svg:path d="M2.06 12.35a1 1 0 0 1 0-.7 10.75 10.75 0 0 1 19.88 0 1 1 0 0 1 0 .7 10.75 10.75 0 0 1-19.88 0"/><svg:circle cx="12" cy="12" r="3"/>
      }
      @case ('eye-off') {
        <svg:path d="M10.73 5.08A10.43 10.43 0 0 1 12 5c7 0 10 7 10 7a13.16 13.16 0 0 1-1.67 2.68"/><svg:path d="M6.61 6.61A13.53 13.53 0 0 0 2 12s3 7 10 7a9.74 9.74 0 0 0 5.39-1.61"/><svg:path d="M9.88 9.88a3 3 0 1 0 4.24 4.24"/><svg:path d="m2 2 20 20"/>
      }
      @case ('check') {
        <svg:path d="M20 6 9 17l-5-5"/>
      }
      @case ('menu') {
        <svg:path d="M4 6h16"/><svg:path d="M4 12h16"/><svg:path d="M4 18h16"/>
      }
      @case ('bag') {
        <svg:path d="M6 2 3 6v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2V6l-3-4Z"/><svg:path d="M3 6h18"/><svg:path d="M16 10a4 4 0 0 1-8 0"/>
      }
      @case ('grid') {
        <svg:rect width="7" height="7" x="3" y="3" rx="1"/><svg:rect width="7" height="7" x="14" y="3" rx="1"/><svg:rect width="7" height="7" x="14" y="14" rx="1"/><svg:rect width="7" height="7" x="3" y="14" rx="1"/>
      }
      @case ('image') {
        <svg:rect width="18" height="18" x="3" y="3" rx="2"/><svg:circle cx="9" cy="9" r="2"/><svg:path d="m21 15-3.09-3.09a2 2 0 0 0-2.82 0L6 21"/>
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

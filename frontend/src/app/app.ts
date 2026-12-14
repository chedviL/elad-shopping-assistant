import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';

/**
 * The root: the sign-in screen or the storefront shell, chosen by the routes (app.routes.ts). The session was already
 * checked with the server before the first render (app.config.ts), so the store never flashes before the sign-in screen.
 */
@Component({
  selector: 'app-root',
  imports: [RouterOutlet],
  template: `<router-outlet />`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {}

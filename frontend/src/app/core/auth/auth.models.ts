// TypeScript mirror of the sign-in contract (backend Shopping.Api/Controllers/AuthController.cs, docs/AUTHENTICATION.md).

/** The signed-in user as the browser may see it: the email only (never an id, a hash or a token). */
export interface CurrentUser {
  email: string;
}

export interface Session {
  authenticated: boolean;
  user: CurrentUser | null;
}

/** A public demo account: its credentials are public by design and shown on the sign-in screen. */
export interface DemoAccount {
  label: string;
  email: string;
  password: string;
}

export interface LoginRequest {
  email: string;
  password: string;
}

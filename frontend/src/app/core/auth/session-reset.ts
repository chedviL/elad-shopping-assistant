import { InjectionToken } from '@angular/core';

/**
 * Everything that holds a user's data in memory registers a reset here (conversation, history, caches). The auth state
 * calls them all when the user signs out, the session ends, or another tab switches account, so nothing of the
 * previous user survives into the next one.
 */
export interface SessionScoped {
  resetForUser(email: string | null): void;
}

export const SESSION_SCOPED = new InjectionToken<SessionScoped[]>('SESSION_SCOPED');

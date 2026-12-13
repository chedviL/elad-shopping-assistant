import { HttpErrorResponse } from '@angular/common/http';
import { TimeoutError } from 'rxjs';

/**
 * A failed public API call, reduced to what the UI needs: the HTTP status (0 = no answer: network or client timeout),
 * the stable ProblemDetails code, the correlation id for support and, for 429, how long to wait.
 * Never carries a stack trace or server internals.
 */
export interface ApiFailure {
  status: number;
  code: string | null;
  correlationId: string | null;
  retryAfterSeconds: number | null;
  /** True when we cannot know whether the server handled the request (no answer, timeout). */
  outcomeUnknown: boolean;
}

export function toApiFailure(error: unknown): ApiFailure {
  if (error instanceof TimeoutError) {
    return { status: 0, code: 'client_timeout', correlationId: null, retryAfterSeconds: null, outcomeUnknown: true };
  }
  if (error instanceof HttpErrorResponse) {
    const body = (typeof error.error === 'object' && error.error) || {};
    const header = error.headers?.get('Retry-After');
    const retryAfter = header !== null && header !== undefined && /^\d+$/.test(header) ? Number(header) : null;
    return {
      status: error.status,
      code: typeof body.code === 'string' ? body.code : null,
      correlationId:
        (typeof body.correlationId === 'string' ? body.correlationId : null) ?? error.headers?.get('X-Correlation-Id') ?? null,
      retryAfterSeconds: retryAfter,
      outcomeUnknown: error.status === 0 || error.status === 502 || error.status === 504,
    };
  }
  return { status: 0, code: null, correlationId: null, retryAfterSeconds: null, outcomeUnknown: true };
}

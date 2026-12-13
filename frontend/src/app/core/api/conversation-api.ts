import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, timeout } from 'rxjs';

import { Conversation, SendMessageRequest, Turn } from './conversation.models';

/**
 * A turn can take up to ~25 s in the AI service and .NET waits up to 60 s, so the browser waits 70 s
 * (docs/ANGULAR_API_HANDOFF.md). A shorter limit would cancel healthy searches.
 */
export const TURN_TIMEOUT_MS = 70_000;

/** The public chat API. The owner is the HttpOnly cookie the server issued: JavaScript never reads or sends context. */
@Injectable({ providedIn: 'root' })
export class ConversationApi {
  private readonly http = inject(HttpClient);

  create(): Observable<Conversation> {
    return this.http.post<Conversation>('/api/conversations', null);
  }

  get(id: string): Observable<Conversation> {
    return this.http.get<Conversation>(`/api/conversations/${encodeURIComponent(id)}`);
  }

  send(id: string, request: SendMessageRequest): Observable<Turn> {
    return this.http
      .post<Turn>(`/api/conversations/${encodeURIComponent(id)}/messages`, request)
      .pipe(timeout({ first: TURN_TIMEOUT_MS }));
  }
}

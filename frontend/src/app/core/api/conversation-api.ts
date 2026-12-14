import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, timeout } from 'rxjs';

import { Conversation, ConversationList, SendMessageRequest, Turn } from './conversation.models';

/**
 * A turn can take up to ~25 s in the AI service and .NET waits up to 60 s, so the browser waits 70 s
 * (docs/ANGULAR_API_HANDOFF.md). A shorter limit would cancel healthy searches.
 */
export const TURN_TIMEOUT_MS = 70_000;

const HISTORY_TIMEOUT_MS = 20_000;

/**
 * The chat API. The owner is the signed-in user of the HttpOnly session cookie (checked by the server on every call):
 * JavaScript never sends a user id, an owner or any conversation context.
 */
@Injectable({ providedIn: 'root' })
export class ConversationApi {
  private readonly http = inject(HttpClient);

  /** The user's conversations, most recently updated first. */
  list(cursor: string | null = null, limit = 20): Observable<ConversationList> {
    let params = new HttpParams().set('limit', limit);
    if (cursor) params = params.set('cursor', cursor);
    return this.http.get<ConversationList>('/api/conversations', { params }).pipe(timeout({ first: HISTORY_TIMEOUT_MS }));
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/conversations/${encodeURIComponent(id)}`).pipe(timeout({ first: HISTORY_TIMEOUT_MS }));
  }

  deleteAll(): Observable<{ deleted: number }> {
    return this.http.delete<{ deleted: number }>('/api/conversations').pipe(timeout({ first: HISTORY_TIMEOUT_MS }));
  }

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

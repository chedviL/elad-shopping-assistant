import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';

import { SkeletonIndexResult, SkeletonRunResult, SystemStatus } from './api.models';

/**
 * The ONLY gateway from Angular to the backend. Angular talks to .NET exclusively
 * (relative URLs, proxied to .NET in development and same-origin in production) —
 * never to the Python service or a model provider.
 */
@Injectable({ providedIn: 'root' })
export class SystemApiService {
  private readonly http = inject(HttpClient);

  /** .NET liveness. Plain text body ("Healthy"), so map the status only. */
  isLive(): Observable<boolean> {
    return this.http
      .get('/health/live', { responseType: 'text', observe: 'response' })
      .pipe(map((r) => r.ok));
  }

  getStatus(): Observable<SystemStatus> {
    return this.http.get<SystemStatus>('/api/system/status');
  }

  runSkeleton(message: string): Observable<SkeletonRunResult> {
    return this.http.post<SkeletonRunResult>('/api/skeleton/run', { message });
  }

  indexSkeleton(): Observable<SkeletonIndexResult> {
    return this.http.post<SkeletonIndexResult>('/api/skeleton/index', {});
  }
}

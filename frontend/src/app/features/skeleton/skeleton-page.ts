import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { JsonPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { finalize } from 'rxjs';

import {
  ApiProblem,
  SkeletonIndexResult,
  SkeletonRunResult,
  SystemStatus,
} from '../../core/api/api.models';
import { SystemApiService } from '../../core/api/system-api.service';

/**
 * TEMPORARY Phase 1 diagnostics page: proves every hop of the walking skeleton.
 * Not the product UI (that comes after the core works — architecture §3.5).
 */
@Component({
  selector: 'app-skeleton-page',
  imports: [FormsModule, JsonPipe],
  templateUrl: './skeleton-page.html',
  styleUrl: './skeleton-page.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SkeletonPage {
  private readonly api = inject(SystemApiService);

  protected readonly status = signal<SystemStatus | null>(null);
  protected readonly statusError = signal<string | null>(null);
  protected readonly statusLoading = signal(false);

  protected readonly message = signal('מה המחיר והמלאי של SKL-001?');
  protected readonly run = signal<SkeletonRunResult | null>(null);
  protected readonly runError = signal<string | null>(null);
  protected readonly running = signal(false);

  protected readonly indexResult = signal<SkeletonIndexResult | null>(null);
  protected readonly indexError = signal<string | null>(null);
  protected readonly indexing = signal(false);

  constructor() {
    this.refreshStatus();
  }

  protected refreshStatus(): void {
    this.statusLoading.set(true);
    this.statusError.set(null);
    this.api
      .getStatus()
      .pipe(finalize(() => this.statusLoading.set(false)))
      .subscribe({
        next: (s) => this.status.set(s),
        error: (e: unknown) => this.statusError.set(describeError(e)),
      });
  }

  protected runSkeleton(): void {
    const text = this.message().trim();
    if (!text || this.running()) return; // no duplicate submissions
    this.running.set(true);
    this.runError.set(null);
    this.run.set(null);
    this.api
      .runSkeleton(text)
      .pipe(finalize(() => this.running.set(false)))
      .subscribe({
        next: (r) => this.run.set(r),
        error: (e: unknown) => this.runError.set(describeError(e)),
      });
  }

  protected indexDocuments(): void {
    if (this.indexing()) return;
    this.indexing.set(true);
    this.indexError.set(null);
    this.api
      .indexSkeleton()
      .pipe(finalize(() => this.indexing.set(false)))
      .subscribe({
        next: (r) => this.indexResult.set(r),
        error: (e: unknown) => this.indexError.set(describeError(e)),
      });
  }
}

/** Turns an HTTP failure into a short message; a failure is never shown as "no results". */
export function describeError(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) return 'השרת אינו זמין (.NET לא הגיב)';
    const problem = (error.error ?? {}) as ApiProblem;
    const code = problem.code ? ` [${problem.code}]` : '';
    const cid = problem.correlationId ? ` (correlation: ${problem.correlationId})` : '';
    return `שגיאה ${error.status}${code}${cid}`;
  }
  return 'שגיאה לא צפויה';
}

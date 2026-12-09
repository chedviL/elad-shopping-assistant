import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { SkeletonRunResult, SystemStatus } from '../../core/api/api.models';
import { SkeletonPage, describeError } from './skeleton-page';

const okStatus: SystemStatus = {
  api: { ok: true, detail: null },
  database: { ok: true, detail: null },
  databaseInfo: { serverVersion: '17.12', pgvectorVersion: '1.0.0' },
  aiService: { ok: true, detail: null },
  aiServiceInfo: {
    status: 'ok',
    llmProvider: 'fake',
    llmModel: 'fake-llm',
    embeddingProvider: 'fake',
    embeddingModel: 'fake-hash-768',
    embeddingDimensions: 768,
  },
};

const runResult: SkeletonRunResult = {
  correlationId: 'abc-123',
  answer: 'SKL-001 עולה 249.90 ₪, במלאי 7',
  llmProvider: 'fake',
  llmModel: 'fake-llm',
  llmCalls: 2,
  embeddingProvider: 'fake',
  embeddingModel: 'fake-hash-768',
  toolCalls: [
    {
      name: 'lookup_test_sku',
      arguments: { sku: 'SKL-001' },
      status: 'ok',
      result: { status: 'found' },
      error: null,
    },
  ],
  nearest: {
    status: 'ok',
    items: [{ id: 1, sku: 'SKL-001', nameHe: 'תיק גב שחור לעבודה', distance: 0.1234 }],
    error: null,
  },
  steps: [{ name: 'llm_turn_1', status: 'ok', durationMs: 3, detail: null }],
};

describe('SkeletonPage', () => {
  let fixture: ComponentFixture<SkeletonPage>;
  let http: HttpTestingController;
  let el: HTMLElement;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [SkeletonPage],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    fixture = TestBed.createComponent(SkeletonPage);
    http = TestBed.inject(HttpTestingController);
    el = fixture.nativeElement;
  });

  afterEach(() => http.verify());

  it('loads and renders component status on start', async () => {
    http.expectOne('/api/system/status').flush(okStatus);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.textContent).toContain('pgvector 1.0.0');
    expect(el.querySelectorAll('.components li.ok').length).toBe(3);
  });

  it('runs the flow once even on double submit and renders the trace', async () => {
    http.expectOne('/api/system/status').flush(okStatus);
    fixture.detectChanges();
    const form = el.querySelector('form')!;
    form.dispatchEvent(new Event('submit'));
    form.dispatchEvent(new Event('submit'));

    const req = http.expectOne('/api/skeleton/run'); // exactly one request
    expect(req.request.body).toEqual({ message: 'מה המחיר והמלאי של SKL-001?' });
    req.flush(runResult);
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el.querySelector('.answer')?.textContent).toContain('249.90');
    expect(el.textContent).toContain('lookup_test_sku');
    expect(el.textContent).toContain('abc-123');
  });

  it('shows a dependency failure as an error, never as an empty result', async () => {
    http.expectOne('/api/system/status').flush(okStatus);
    fixture.detectChanges();
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    http
      .expectOne('/api/skeleton/run')
      .flush(
        { code: 'ai_service_unavailable', correlationId: 'cid-9' },
        { status: 503, statusText: 'Service Unavailable' },
      );
    await fixture.whenStable();
    fixture.detectChanges();

    const alert = el.querySelector('[role="alert"]');
    expect(alert?.textContent).toContain('503');
    expect(alert?.textContent).toContain('ai_service_unavailable');
    expect(el.querySelector('.answer')).toBeNull();
  });
});

describe('describeError', () => {
  it('reports an unreachable server for status 0', () => {
    expect(describeError(new HttpErrorResponse({ status: 0 }))).toContain('אינו זמין');
  });
});

import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { SystemApiService } from './system-api.service';

describe('SystemApiService', () => {
  let api: SystemApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(SystemApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('calls only relative .NET URLs (never the Python service)', () => {
    api.getStatus().subscribe();
    api.runSkeleton('שלום').subscribe();
    api.indexSkeleton().subscribe();
    api.isLive().subscribe();

    const status = http.expectOne('/api/system/status');
    expect(status.request.method).toBe('GET');
    const run = http.expectOne('/api/skeleton/run');
    expect(run.request.method).toBe('POST');
    expect(run.request.body).toEqual({ message: 'שלום' });
    const index = http.expectOne('/api/skeleton/index');
    expect(index.request.method).toBe('POST');
    const live = http.expectOne('/health/live');
    expect(live.request.responseType).toBe('text');
  });

  it('maps liveness to true on 200', () => {
    let result: boolean | undefined;
    api.isLive().subscribe((v) => (result = v));
    http.expectOne('/health/live').flush('Healthy');
    expect(result).toBe(true);
  });
});

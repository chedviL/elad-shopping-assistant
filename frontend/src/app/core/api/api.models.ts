// TypeScript mirror of the .NET public contracts (Shopping.Application/Skeleton/SkeletonContracts.cs).
// TEMPORARY Phase 1 diagnostics contracts — not the final chat/catalog API.

export interface ComponentStatus {
  ok: boolean;
  detail: string | null;
}

export interface DatabaseInfo {
  serverVersion: string;
  pgvectorVersion: string | null;
}

export interface AiServiceInfo {
  status: string;
  llmProvider: string;
  llmModel: string;
  embeddingProvider: string;
  embeddingModel: string;
  embeddingDimensions: number;
}

export interface SystemStatus {
  api: ComponentStatus;
  database: ComponentStatus;
  databaseInfo: DatabaseInfo | null;
  aiService: ComponentStatus;
  aiServiceInfo: AiServiceInfo | null;
}

export interface AiStep {
  name: string;
  status: 'ok' | 'error' | 'skipped';
  durationMs: number;
  detail: string | null;
}

export interface ToolCallRecord {
  name: string;
  arguments: Record<string, unknown>;
  status: 'ok' | 'rejected' | 'error';
  result: Record<string, unknown> | null;
  error: string | null;
}

export interface NearestItem {
  id: number;
  sku: string;
  nameHe: string;
  distance: number;
}

export interface SkeletonRunResult {
  correlationId: string;
  answer: string;
  llmProvider: string;
  llmModel: string;
  llmCalls: number;
  embeddingProvider: string;
  embeddingModel: string;
  toolCalls: ToolCallRecord[];
  nearest: { status: 'ok' | 'error'; items: NearestItem[]; error: string | null };
  steps: AiStep[];
}

export interface SkeletonIndexResult {
  embeddingModel: string;
  requested: number;
  indexed: number;
}

/** ProblemDetails body returned by .NET on errors (code is machine-readable). */
export interface ApiProblem {
  title?: string;
  status?: number;
  code?: string;
  correlationId?: string;
}

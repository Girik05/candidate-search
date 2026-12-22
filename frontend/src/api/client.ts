// The one fetch wrapper every API call goes through.
import { API_BASE_URL } from '../config';
import type { ProblemDetails } from '../types/api';
import { toProblemDetails } from './guards';

/** A non-2xx response. message is the API's own text (problem+json) when it sent one. */
export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails | null;

  constructor(status: number, problem: ProblemDetails | null, message?: string) {
    super(message ?? describeProblem(status, problem));
    this.name = 'ApiError';
    this.status = status;
    this.problem = problem;
  }
}

/**
 * Human-readable text from a problem+json body: validation messages first,
 * then detail, then title, then a status-only fallback.
 */
export function describeProblem(status: number, problem: ProblemDetails | null): string {
  const validation = problem?.errors ? Object.values(problem.errors).flat() : [];
  if (validation.length > 0) return validation.join(' ');
  return problem?.detail ?? problem?.title ?? `Request failed (HTTP ${status}).`;
}

export interface RequestOptions<T> {
  method?: 'GET' | 'POST';
  body?: unknown;
  signal?: AbortSignal;
  /** Runtime check of the 2xx body; the response is rejected if it fails. */
  validate: (json: unknown) => json is T;
}

export async function request<T>(path: string, options: RequestOptions<T>): Promise<T> {
  if (API_BASE_URL === null) throw new Error('VITE_API_BASE_URL is not configured.');

  const headers = new Headers({ Accept: 'application/json' });
  let body: string | undefined;
  if (options.body !== undefined) {
    headers.set('Content-Type', 'application/json');
    body = JSON.stringify(options.body);
  }

  const response = await fetch(`${API_BASE_URL}${path}`, {
    method: options.method ?? 'GET',
    headers,
    body,
    signal: options.signal,
  });

  const json = await readJson(response);
  if (!response.ok) throw new ApiError(response.status, toProblemDetails(json));
  if (!options.validate(json)) {
    throw new ApiError(response.status, null, 'The server sent a response in an unexpected format.');
  }
  return json;
}

/** Body as JSON, or null when it is empty or not JSON (e.g. an HTML error page from a proxy). */
async function readJson(response: Response): Promise<unknown> {
  const text = await response.text();
  if (text === '') return null;
  try {
    const parsed: unknown = JSON.parse(text);
    return parsed;
  } catch {
    return null;
  }
}

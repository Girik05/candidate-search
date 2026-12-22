// The one fetch wrapper every API call goes through: base URL, JSON, bearer
// header, problem+json errors, and THE 401 interceptor.
import { getToken, clearToken } from '../auth/token';
import { API_BASE_URL } from '../config';
import type { ProblemDetails } from '../types/api';
import { toProblemDetails } from './guards';

export type ApiErrorKind =
  | 'http' // non-2xx response
  | 'network' // no response at all (API down, DNS, CORS failure, offline)
  | 'unauthorized' // 401 on an authenticated request — already handled by the interceptor
  | 'invalid-response'; // 2xx, but the body is not what the DTO says

export class ApiError extends Error {
  readonly kind: ApiErrorKind;
  /** HTTP status; 0 when there was no response. */
  readonly status: number;
  readonly problem: ProblemDetails | null;

  constructor(kind: ApiErrorKind, status: number, problem: ProblemDetails | null, message?: string) {
    super(message ?? describeProblem(status, problem));
    this.name = 'ApiError';
    this.kind = kind;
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

/** A request cancelled through its AbortSignal — superseded, not failed. */
export function isAbortError(error: unknown): boolean {
  return error instanceof DOMException && error.name === 'AbortError';
}

// ---------- 401 handling ----------

export type UnauthorizedReason = 'expired' | 'invalid' | 'required';
type UnauthorizedHandler = (reason: UnauthorizedReason) => void;

let unauthorizedHandler: UnauthorizedHandler | null = null;

/**
 * Registered once by the app shell to navigate to the login screen. The client
 * stays router-agnostic; deciding THAT the session is over, and clearing the
 * token, happens only in request() below.
 */
export function setUnauthorizedHandler(handler: UnauthorizedHandler | null): void {
  unauthorizedHandler = handler;
}

function endSession(reason: UnauthorizedReason, problem: ProblemDetails | null): never {
  clearToken();
  unauthorizedHandler?.(reason);
  throw new ApiError('unauthorized', 401, problem);
}

// ---------- request ----------

export interface RequestOptions<T> {
  method?: 'GET' | 'POST';
  body?: unknown;
  signal?: AbortSignal;
  /** Send `Authorization: Bearer <token>` and treat a 401 as the session ending. */
  auth?: boolean;
  /** Runtime check of the 2xx body; the response is rejected if it fails. */
  validate: (json: unknown) => json is T;
}

export async function request<T>(path: string, options: RequestOptions<T>): Promise<T> {
  if (API_BASE_URL === null) throw new Error('VITE_API_BASE_URL is not configured.');

  const headers = new Headers({ Accept: 'application/json' });
  if (options.auth) {
    const token = getToken();
    if (token === null) endSession('required', null);
    headers.set('Authorization', `Bearer ${token}`);
  }

  let body: string | undefined;
  if (options.body !== undefined) {
    headers.set('Content-Type', 'application/json');
    body = JSON.stringify(options.body);
  }

  let response: Response;
  try {
    response = await fetch(`${API_BASE_URL}${path}`, {
      method: options.method ?? 'GET',
      headers,
      body,
      signal: options.signal,
    });
  } catch (error) {
    if (isAbortError(error)) throw error; // superseded by a newer request: not an error to show
    throw new ApiError(
      'network',
      0,
      null,
      'Could not reach the server. Check your connection and that the API is running, then try again.',
    );
  }

  const json = await readJson(response);

  // THE 401 interceptor — the only place that reacts to an ended session.
  // Only for authenticated requests: a 401 from /api/auth/login means "wrong
  // password" and must reach the login form, not redirect to it.
  // x-token-expired is readable cross-origin because the API exposes it
  // (Access-Control-Expose-Headers).
  if (response.status === 401 && options.auth) {
    endSession(response.headers.get('x-token-expired') === 'true' ? 'expired' : 'invalid', toProblemDetails(json));
  }

  if (!response.ok) throw new ApiError('http', response.status, toProblemDetails(json));
  if (!options.validate(json)) {
    throw new ApiError('invalid-response', response.status, null, 'The server sent a response in an unexpected format.');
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

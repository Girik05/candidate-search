import { useEffect, useRef, useState } from 'react';
import { ApiError, isAbortError } from '../api/client';
import { searchCandidates } from '../api/candidates';
import { toQueryString } from '../lib/searchParams';
import type { CandidateSearchParams, CandidateSearchResponse } from '../types/api';

export type SearchStatus =
  | { kind: 'idle' }
  | { kind: 'loading'; previous: CandidateSearchResponse | null }
  | { kind: 'success'; data: CandidateSearchResponse }
  /** status: HTTP status of the failure, 0 when the server could not be reached. */
  | { kind: 'error'; message: string; status: number };

type Settled =
  | { key: string; ok: true; data: CandidateSearchResponse }
  | { key: string; ok: false; message: string; status: number };

/**
 * Runs the search for `params` and reports an explicit status. `params: null`
 * means "do not search" (the URL held values the request cannot carry).
 *
 * Stale-response guard, two layers:
 *  1. each new request aborts the previous one (AbortController), so a slow
 *     old response is cancelled on the wire;
 *  2. a request sequence number: a response that had already resolved before
 *     it could be aborted is still dropped unless it belongs to the newest
 *     request. Only the latest request can ever render.
 *
 * `refreshKey` re-runs an identical search (Search on unchanged filters, Retry).
 */
export function useCandidateSearch(params: CandidateSearchParams | null, refreshKey: number): SearchStatus {
  const key = params === null ? null : `${toQueryString(params)}#${refreshKey}`;
  const latestRequest = useRef(0);
  const [settled, setSettled] = useState<Settled | null>(null);
  const [lastSuccess, setLastSuccess] = useState<CandidateSearchResponse | null>(null);

  useEffect(() => {
    if (params === null || key === null) return;
    const requestId = ++latestRequest.current;
    const controller = new AbortController();

    searchCandidates(params, controller.signal).then(
      (data) => {
        if (requestId !== latestRequest.current) return; // stale
        setSettled({ key, ok: true, data });
        setLastSuccess(data);
      },
      (error: unknown) => {
        if (isAbortError(error) || requestId !== latestRequest.current) return; // superseded
        // 401: the client's interceptor has already cleared the token and is
        // redirecting to /login — nothing to show here.
        if (error instanceof ApiError && error.kind === 'unauthorized') return;
        setSettled({
          key,
          ok: false,
          message: describeError(error),
          status: error instanceof ApiError ? error.status : 0,
        });
      },
    );

    return () => controller.abort();
    // key encodes params and refreshKey; params' identity follows the URL.
  }, [key, params]);

  if (key === null) return { kind: 'idle' };
  // Loading = the newest settled response is not for the current key yet.
  if (settled === null || settled.key !== key) return { kind: 'loading', previous: lastSuccess };
  return settled.ok
    ? { kind: 'success', data: settled.data }
    : { kind: 'error', message: settled.message, status: settled.status };
}

function describeError(error: unknown): string {
  if (error instanceof ApiError) {
    return error.kind === 'http' && error.status >= 500
      ? `The server had a problem (HTTP ${error.status}): ${error.message}`
      : error.message;
  }
  return 'Something went wrong while searching. Please try again.';
}

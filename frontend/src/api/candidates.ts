import type { CandidateSearchParams, CandidateSearchResponse } from '../types/api';
import { toQueryString } from '../lib/searchParams';
import { request } from './client';
import { isCandidateSearchResponse } from './guards';

/**
 * GET /api/candidates/search with the given filters, paging and sort.
 * Authenticated: sends the bearer token; a 401 ends the session (client.ts).
 */
export function searchCandidates(
  params: CandidateSearchParams,
  signal?: AbortSignal,
): Promise<CandidateSearchResponse> {
  const query = toQueryString(params);
  return request(`/api/candidates/search${query === '' ? '' : `?${query}`}`, {
    auth: true,
    validate: isCandidateSearchResponse,
    signal,
  });
}

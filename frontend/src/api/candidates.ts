import type { CandidateSearchParams, CandidateSearchResponse, FilterOptionsResponse } from '../types/api';
import { toQueryString } from '../lib/searchParams';
import { request } from './client';
import { isCandidateSearchResponse, isFilterOptionsResponse } from './guards';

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

/**
 * GET /api/candidates/filter-options — the education and gender values the
 * API accepts, from the backend's own vocabulary. The filter panel renders
 * from this, so the frontend holds no copy of either list.
 */
export function getFilterOptions(signal?: AbortSignal): Promise<FilterOptionsResponse> {
  return request('/api/candidates/filter-options', {
    auth: true,
    validate: isFilterOptionsResponse,
    signal,
  });
}

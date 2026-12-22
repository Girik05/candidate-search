import { useCallback, useEffect, useMemo, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router';
import { searchCandidates } from '../api/candidates';
import type { LoginState } from '../auth/loginState';
import { clearToken } from '../auth/token';
import { FilterPanel } from '../components/FilterPanel';
import { Pagination } from '../components/Pagination';
import { ResultsTable } from '../components/ResultsTable';
import {
  filtersFromParams,
  filtersKey,
  paramsFromFilters,
  parseSearchParams,
  toQueryString,
  validateFilters,
} from '../lib/searchParams';
import type { CandidateSearchParams, CandidateSearchResponse } from '../types/api';
import { EMPTY_FILTERS, type SearchFilters } from '../types/search';

/** Search-as-you-type waits this long after the last change. */
const SEARCH_DEBOUNCE_MS = 400;

/**
 * The browser URL is the single source of truth for the APPLIED search
 * (filters + page + page size): a search is shareable and survives a refresh.
 * The form holds a DRAFT, applied by Search, by debounced typing, or cleared by
 * Reset. Applying new filters always returns to page 1.
 */
export default function CandidateSearch() {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();

  const search = searchParams.toString();
  const applied = useMemo(() => parseSearchParams(new URLSearchParams(search)), [search]);
  const appliedFiltersKey = filtersKey(applied);

  const [draft, setDraft] = useState<SearchFilters>(() => filtersFromParams(applied));
  const draftError = validateFilters(draft);
  const [refreshCount, setRefreshCount] = useState(0);
  const [result, setResult] = useState<CandidateSearchResponse | null>(null);

  const go = useCallback(
    (params: CandidateSearchParams, replace = false) => {
      const query = toQueryString(params, { omitDefaults: true });
      navigate({ search: query === '' ? '' : `?${query}` }, { replace });
    },
    [navigate],
  );

  const applyFilters = useCallback(
    (filters: SearchFilters, replace = false) =>
      go(
        {
          ...paramsFromFilters(filters),
          page: 1, // new filters => new result set => first page
          pageSize: applied.pageSize,
          sortBy: applied.sortBy,
          sortOrder: applied.sortOrder,
        },
        replace,
      ),
    [go, applied.pageSize, applied.sortBy, applied.sortOrder],
  );

  // URL -> form, but only when the URL changed from outside the form (back /
  // forward, a pasted link); a change the form itself applied already matches.
  // Done during render ("adjusting state when a prop changes"), not in an
  // effect, so there is no extra render with a stale form.
  const [syncedFiltersKey, setSyncedFiltersKey] = useState(appliedFiltersKey);
  if (syncedFiltersKey !== appliedFiltersKey) {
    setSyncedFiltersKey(appliedFiltersKey);
    if (filtersKey(paramsFromFilters(draft)) !== appliedFiltersKey) setDraft(filtersFromParams(applied));
  }

  // Search-as-you-type: apply the draft once typing pauses (replace, so each
  // keystroke does not become a history entry).
  useEffect(() => {
    if (draftError !== null) return;
    if (filtersKey(paramsFromFilters(draft)) === appliedFiltersKey) return;
    const timer = window.setTimeout(() => applyFilters(draft, true), SEARCH_DEBOUNCE_MS);
    return () => window.clearTimeout(timer);
  }, [draft, draftError, appliedFiltersKey, applyFilters]);

  useEffect(() => {
    searchCandidates(applied).then(setResult, (error: unknown) => {
      console.error('Search failed', error);
    });
  }, [applied, refreshCount]);

  const handleSearch = () => {
    if (draftError !== null) return;
    applyFilters(draft);
    setRefreshCount((n) => n + 1); // Search on unchanged filters re-runs the query
  };

  const handleReset = () => {
    setDraft(EMPTY_FILTERS);
    go({ page: 1, pageSize: applied.pageSize }); // clear filters AND back to page 1
  };

  const handleLogout = () => {
    clearToken();
    const state: LoginState = { reason: 'signedOut' };
    navigate('/login', { replace: true, state });
  };

  return (
    <div className="page">
      <header className="topbar">
        <h1>Candidate search</h1>
        <button type="button" onClick={handleLogout}>
          Log out
        </button>
      </header>

      <div className="layout">
        <aside>
          <FilterPanel
            filters={draft}
            validationMessage={draftError}
            onChange={setDraft}
            onSearch={handleSearch}
            onReset={handleReset}
          />
        </aside>

        <main className="results-pane">
          <ResultsTable items={result?.items ?? []} />
          {result !== null && (
            <Pagination
              page={result.page}
              pageSize={result.pageSize}
              totalCount={result.totalCount}
              onPageChange={(page) => go({ ...applied, page })}
              onPageSizeChange={(pageSize) => go({ ...applied, page: 1, pageSize })}
            />
          )}
        </main>
      </div>
    </div>
  );
}

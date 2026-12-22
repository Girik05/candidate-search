import { useCallback, useEffect, useMemo, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router';
import type { LoginState } from '../auth/loginState';
import { clearToken } from '../auth/token';
import { FilterPanel } from '../components/FilterPanel';
import { Pagination } from '../components/Pagination';
import { ResultsTable, type TableBody } from '../components/ResultsTable';
import { SortControl } from '../components/SortControl';
import { useCandidateSearch } from '../hooks/useCandidateSearch';
import { useFilterOptions } from '../hooks/useFilterOptions';
import {
  filtersFromParams,
  filtersKey,
  keepableViewPrefs,
  paramsFromFilters,
  parseSearchParams,
  toQueryString,
  validateFilters,
} from '../lib/searchParams';
import type { CandidateSearchParams } from '../types/api';
import { EMPTY_FILTERS, type SearchFilters } from '../types/search';

/** Search-as-you-type waits this long after the last change. */
const SEARCH_DEBOUNCE_MS = 400;

/**
 * The browser URL is the single source of truth for the APPLIED search
 * (filters + page + page size + sort): a search is shareable and survives a
 * refresh. The form holds a DRAFT, applied by Search, by debounced typing (text,
 * checkboxes, dates), on blur (ages), or cleared by Reset. Applying new filters
 * always returns to page 1.
 */
export default function CandidateSearch() {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();

  const search = searchParams.toString();
  const { params: applied, invalid } = useMemo(() => parseSearchParams(new URLSearchParams(search)), [search]);
  const appliedFiltersKey = filtersKey(applied);

  const [draft, setDraft] = useState<SearchFilters>(() => filtersFromParams(applied));
  // true only after the user edits a debounced field; URL-driven form updates
  // never trigger a search by themselves.
  const [dirty, setDirty] = useState(false);
  const draftError = validateFilters(draft);
  const [refreshCount, setRefreshCount] = useState(0);
  // A URL with values the request cannot carry is shown as an error, not sent.
  const status = useCandidateSearch(invalid.length > 0 ? null : applied, refreshCount);
  const filterOptions = useFilterOptions();

  const go = useCallback(
    (params: CandidateSearchParams, replace = false) => {
      const query = toQueryString(params, { omitDefaults: true });
      navigate({ search: query === '' ? '' : `?${query}` }, { replace });
    },
    [navigate],
  );

  const applyFilters = useCallback(
    (filters: SearchFilters, replace = false) => {
      setDirty(false);
      go(
        {
          ...paramsFromFilters(filters),
          page: 1, // new filters => new result set => first page
          pageSize: applied.pageSize,
          sortBy: applied.sortBy,
          sortOrder: applied.sortOrder,
        },
        replace,
      );
    },
    [go, applied.pageSize, applied.sortBy, applied.sortOrder],
  );

  // URL -> form, but only when the URL changed from outside the form (back /
  // forward, a pasted link); a change the form itself applied already matches.
  // Done during render ("adjusting state when a prop changes"), not in an
  // effect, so there is no extra render with a stale form.
  const [syncedFiltersKey, setSyncedFiltersKey] = useState(appliedFiltersKey);
  if (syncedFiltersKey !== appliedFiltersKey) {
    setSyncedFiltersKey(appliedFiltersKey);
    if (filtersKey(paramsFromFilters(draft)) !== appliedFiltersKey) {
      setDraft(filtersFromParams(applied));
      setDirty(false);
    }
  }

  // Search-as-you-type for user edits: apply the draft once typing pauses
  // (replace, so each keystroke does not become a history entry).
  useEffect(() => {
    if (!dirty || draftError !== null) return;
    if (filtersKey(paramsFromFilters(draft)) === appliedFiltersKey) return;
    const timer = window.setTimeout(() => applyFilters(draft, true), SEARCH_DEBOUNCE_MS);
    return () => window.clearTimeout(timer);
  }, [draft, dirty, draftError, appliedFiltersKey, applyFilters]);

  const handleChange = (next: SearchFilters) => {
    setDraft(next);
    setDirty(true);
  };

  // An age input lost focus: search now if the draft differs and is valid.
  const handleCommit = () => {
    if (draftError === null && filtersKey(paramsFromFilters(draft)) !== appliedFiltersKey) {
      applyFilters(draft, true);
    }
  };

  const handleSearch = () => {
    if (draftError !== null) return;
    if (filtersKey(paramsFromFilters(draft)) === appliedFiltersKey) {
      retry(); // unchanged filters: re-run the same query
    } else {
      applyFilters(draft); // new filters: the URL change triggers exactly one request
    }
  };

  // Clear the filters AND go back to page 1. Page size and sort are kept only
  // if the API accepts them, so Reset is always a way out of a rejected link.
  const handleReset = () => {
    setDraft(EMPTY_FILTERS);
    setDirty(false);
    go({ page: 1, ...keepableViewPrefs(applied) });
  };

  const retry = () => setRefreshCount((n) => n + 1);
  const firstPage = () => go({ ...applied, page: 1 });
  const resetAction = { label: 'Reset filters', onClick: handleReset };

  // Every state explicit: invalid link, loading, error, empty, past-the-end, rows.
  let body: TableBody;
  if (invalid.length > 0) {
    body = { kind: 'error', message: `This link contains invalid search values: ${invalid.join(' ')}`, action: resetAction };
  } else if (status.kind === 'idle' || status.kind === 'loading') {
    // Keep the previous rows on screen (dimmed) while refreshing; with nothing
    // to keep, show an explicit loading row rather than an empty table.
    const previous = status.kind === 'loading' ? status.previous : null;
    body =
      previous === null || previous.items.length === 0
        ? { kind: 'loading' }
        : { kind: 'rows', items: previous.items, busy: true };
  } else if (status.kind === 'error') {
    // 4xx: the search itself was rejected (bad value in the link) — retrying
    // cannot help, resetting can. Otherwise (network, 5xx) offer a retry.
    const rejected = status.status >= 400 && status.status < 500;
    body = {
      kind: 'error',
      message: status.message,
      action: rejected ? resetAction : { label: 'Retry', onClick: retry },
    };
  } else if (status.data.items.length > 0) {
    body = { kind: 'rows', items: status.data.items, busy: false };
  } else {
    body = status.data.totalCount > 0 ? { kind: 'pastEnd', onFirstPage: firstPage } : { kind: 'empty' };
  }
  const shown = status.kind === 'success' ? status.data : status.kind === 'loading' ? status.previous : null;
  const loading = status.kind === 'loading';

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
            options={filterOptions}
            validationMessage={draftError}
            onChange={handleChange}
            onDraftChange={setDraft}
            onCommit={handleCommit}
            onSearch={handleSearch}
            onReset={handleReset}
          />
        </aside>

        <main className="results-pane">
          <div className="results-bar">
            <div className="status" role="status" aria-live="polite">
              {loading && (
                <>
                  <span className="spinner" aria-hidden="true" /> Loading candidates…
                </>
              )}
            </div>
            <SortControl
              sortBy={applied.sortBy}
              sortOrder={applied.sortOrder}
              disabled={loading}
              // new ordering => back to page 1; filters and page size kept
              onChange={(sortBy, sortOrder) => go({ ...applied, page: 1, sortBy, sortOrder })}
            />
          </div>
          <ResultsTable body={body} />
          {shown !== null && (
            <Pagination
              page={shown.page}
              pageSize={shown.pageSize}
              totalCount={shown.totalCount}
              disabled={loading}
              onPageChange={(page) => go({ ...applied, page })}
              onPageSizeChange={(pageSize) => go({ ...applied, page: 1, pageSize })}
            />
          )}
        </main>
      </div>
    </div>
  );
}

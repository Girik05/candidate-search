// Conversions between the filter form, CandidateSearchParams and query strings.
import type { CandidateSearchParams, SortBy, SortOrder } from '../types/api';
import { DEFAULT_PAGE_SIZE, MAX_AGE, MIN_AGE, PAGE_SIZE_OPTIONS, type SearchFilters } from '../types/search';

export const SORT_BY: readonly SortBy[] = ['createdAt', 'lastLoginAt', 'age'];
export const SORT_ORDER: readonly SortOrder[] = ['asc', 'desc'];

/**
 * Query string for search params — used for BOTH the API request and the
 * browser URL, so a shared link reproduces the exact API call.
 *
 * education is ONE parameter with literal commas (education=B.Tech,MBA), the
 * format the API parses. Each value is percent-encoded on its own and the
 * separating commas are left as they are — a comma is legal in a query string
 * (RFC 3986 sub-delims), whereas URLSearchParams would turn it into %2C.
 *
 * omitDefaults drops page=1 and pageSize=20 (for a tidy browser URL); the API
 * request always sends both explicitly.
 */
export function toQueryString(p: CandidateSearchParams, options: { omitDefaults?: boolean } = {}): string {
  const parts: string[] = [];
  const add = (key: string, value: string | number | undefined) => {
    if (value === undefined || value === '') return;
    parts.push(`${key}=${encodeURIComponent(String(value))}`);
  };

  add('minAge', p.minAge);
  add('maxAge', p.maxAge);
  add('gender', p.gender);
  add('location', p.location);
  if (p.education !== undefined && p.education.length > 0) {
    parts.push(`education=${p.education.map(encodeURIComponent).join(',')}`);
  }
  add('createdFrom', p.createdFrom);
  add('createdTo', p.createdTo);
  add('lastLoginFrom', p.lastLoginFrom);
  add('lastLoginTo', p.lastLoginTo);
  if (!(options.omitDefaults && p.page === 1)) add('page', p.page);
  if (!(options.omitDefaults && p.pageSize === DEFAULT_PAGE_SIZE)) add('pageSize', p.pageSize);
  add('sortBy', p.sortBy);
  add('sortOrder', p.sortOrder);
  return parts.join('&');
}

export interface ParsedSearch {
  params: CandidateSearchParams;
  /**
   * URL values that cannot even be represented in the request (e.g.
   * minAge=abc). Shown as an error; the search is not sent.
   */
  invalid: string[];
}

/**
 * Reads search params from the browser URL. Nothing is silently dropped:
 *  - every value the request can carry is passed through as typed, and the
 *    API — the one validator — answers a bad one (sortBy=nonsense,
 *    pageSize=500, an unknown education, a malformed date) with a 400 that the
 *    search screen shows, so the frontend and the API always agree;
 *  - a value that cannot be carried at all (a non-integer where the API
 *    takes an int) is reported in `invalid` instead.
 */
export function parseSearchParams(sp: URLSearchParams): ParsedSearch {
  const invalid: string[] = [];
  const text = (key: string): string | undefined => {
    const v = sp.get(key)?.trim();
    return v === undefined || v === '' ? undefined : v;
  };
  const int = (key: string): number | undefined => {
    const v = text(key);
    if (v === undefined) return undefined;
    const n = Number(v);
    if (Number.isInteger(n)) return n; // range is the API's to judge
    invalid.push(`${key} must be a whole number (got "${v}").`);
    return undefined;
  };

  const education = uniqueIgnoringCase((text('education') ?? '').split(','));

  const params: CandidateSearchParams = {
    minAge: int('minAge'),
    maxAge: int('maxAge'),
    gender: text('gender'),
    location: text('location'),
    education: education.length > 0 ? education : undefined,
    createdFrom: text('createdFrom'),
    createdTo: text('createdTo'),
    lastLoginFrom: text('lastLoginFrom'),
    lastLoginTo: text('lastLoginTo'),
    page: int('page') ?? 1,
    pageSize: int('pageSize') ?? DEFAULT_PAGE_SIZE,
    sortBy: text('sortBy'),
    sortOrder: text('sortOrder'),
  };
  return { params, invalid };
}

/** A known sort field (case-insensitive, like the API), canonical spelling; undefined otherwise. */
export function knownSortBy(value: string | undefined): SortBy | undefined {
  return value === undefined ? undefined : SORT_BY.find((s) => sameValue(s, value));
}

/** A known sort order (case-insensitive, like the API); undefined otherwise. */
export function knownSortOrder(value: string | undefined): SortOrder | undefined {
  return value === undefined ? undefined : SORT_ORDER.find((s) => sameValue(s, value));
}

/**
 * The view preferences (page size, sort) worth keeping across a Reset: only
 * values the API accepts, so Reset always gets the user out of a 400.
 */
export function keepableViewPrefs(p: CandidateSearchParams): CandidateSearchParams {
  const sortBy = knownSortBy(p.sortBy);
  const sortOrder = knownSortOrder(p.sortOrder);
  const sortOk = (p.sortBy === undefined || sortBy !== undefined) && (p.sortOrder === undefined || sortOrder !== undefined);
  return {
    pageSize: PAGE_SIZE_OPTIONS.find((s) => s === p.pageSize) ?? DEFAULT_PAGE_SIZE,
    sortBy: sortOk ? sortBy : undefined,
    sortOrder: sortOk ? sortOrder : undefined,
  };
}

/** Form state for the given params (numbers become strings, absent becomes ''). */
export function filtersFromParams(p: CandidateSearchParams): SearchFilters {
  return {
    minAge: p.minAge?.toString() ?? '',
    maxAge: p.maxAge?.toString() ?? '',
    gender: p.gender ?? '',
    location: p.location ?? '',
    education: p.education ?? [],
    createdFrom: p.createdFrom ?? '',
    createdTo: p.createdTo ?? '',
    lastLoginFrom: p.lastLoginFrom ?? '',
    lastLoginTo: p.lastLoginTo ?? '',
  };
}

/** The filter part of the search params for the given form state. */
export function paramsFromFilters(f: SearchFilters): CandidateSearchParams {
  const location = f.location.trim();
  return {
    minAge: toInt(f.minAge),
    maxAge: toInt(f.maxAge),
    gender: f.gender === '' ? undefined : f.gender,
    location: location === '' ? undefined : location,
    education: f.education.length > 0 ? f.education : undefined,
    createdFrom: f.createdFrom === '' ? undefined : f.createdFrom,
    createdTo: f.createdTo === '' ? undefined : f.createdTo,
    lastLoginFrom: f.lastLoginFrom === '' ? undefined : f.lastLoginFrom,
    lastLoginTo: f.lastLoginTo === '' ? undefined : f.lastLoginTo,
  };
}

/** Comparable key for just the filters (ignores page, page size and sort). */
export function filtersKey(p: CandidateSearchParams): string {
  return toQueryString({ ...p, page: undefined, pageSize: undefined, sortBy: undefined, sortOrder: undefined });
}

/**
 * Client-side checks that stop an obviously invalid search before it is sent.
 * The API validates the same rules and its 400 message is shown if one slips by.
 */
export function validateFilters(f: SearchFilters): string | null {
  for (const [label, value] of [['Min age', f.minAge], ['Max age', f.maxAge]] as const) {
    if (value.trim() === '') continue;
    const n = Number(value);
    if (!Number.isInteger(n) || n < MIN_AGE || n > MAX_AGE) {
      return `${label} must be a whole number between ${MIN_AGE} and ${MAX_AGE}.`;
    }
  }
  const min = toInt(f.minAge);
  const max = toInt(f.maxAge);
  if (min !== undefined && max !== undefined && min > max) return 'Min age cannot be greater than max age.';
  if (f.createdFrom !== '' && f.createdTo !== '' && f.createdFrom > f.createdTo) {
    return 'Created "from" date is after the "to" date.';
  }
  if (f.lastLoginFrom !== '' && f.lastLoginTo !== '' && f.lastLoginFrom > f.lastLoginTo) {
    return 'Last login "from" date is after the "to" date.';
  }
  return null;
}

/** Case-insensitive match of a vocabulary value (the API's matching rule). */
export function sameValue(a: string, b: string): boolean {
  return a.trim().toLowerCase() === b.trim().toLowerCase();
}

function toInt(value: string): number | undefined {
  if (value.trim() === '') return undefined;
  const n = Number(value);
  return Number.isInteger(n) ? n : undefined;
}

/** Trimmed, empty entries dropped, case-insensitive duplicates removed (first spelling kept). */
function uniqueIgnoringCase(values: readonly string[]): string[] {
  const result: string[] = [];
  for (const raw of values) {
    const v = raw.trim();
    if (v !== '' && !result.some((r) => sameValue(r, v))) result.push(v);
  }
  return result;
}

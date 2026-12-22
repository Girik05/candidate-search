// Conversions between the filter form, CandidateSearchParams and query strings.
import type { CandidateSearchParams, SortBy, SortOrder } from '../types/api';
import {
  DEFAULT_PAGE_SIZE,
  EDUCATION_OPTIONS,
  GENDER_OPTIONS,
  MAX_AGE,
  MIN_AGE,
  PAGE_SIZE_OPTIONS,
  type Education,
  type SearchFilters,
} from '../types/search';

const SORT_BY: readonly SortBy[] = ['createdAt', 'lastLoginAt', 'age'];
const SORT_ORDER: readonly SortOrder[] = ['asc', 'desc'];
const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/;
const MAX_PAGE = 1_000_000;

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

/**
 * Reads search params from the browser URL. The URL is user-editable, so
 * anything invalid is dropped rather than sent to the API: unknown education
 * or gender values, non-integer ages, malformed dates, unsupported page sizes.
 */
export function parseSearchParams(sp: URLSearchParams): CandidateSearchParams {
  const text = (key: string): string | undefined => {
    const v = sp.get(key)?.trim();
    return v === undefined || v === '' ? undefined : v;
  };
  const int = (key: string, min: number, max: number): number | undefined => {
    const v = text(key);
    if (v === undefined) return undefined;
    const n = Number(v);
    return Number.isInteger(n) && n >= min && n <= max ? n : undefined;
  };
  const date = (key: string): string | undefined => {
    const v = text(key);
    return v !== undefined && ISO_DATE.test(v) ? v : undefined;
  };

  const education = uniqueInOptionOrder(
    (text('education') ?? '').split(',').map((e) => canonical(EDUCATION_OPTIONS, e)),
  );
  const pageSize = int('pageSize', 1, 100);

  return {
    minAge: int('minAge', MIN_AGE, MAX_AGE),
    maxAge: int('maxAge', MIN_AGE, MAX_AGE),
    gender: canonical(GENDER_OPTIONS, text('gender')),
    location: text('location'),
    education: education.length > 0 ? education : undefined,
    createdFrom: date('createdFrom'),
    createdTo: date('createdTo'),
    lastLoginFrom: date('lastLoginFrom'),
    lastLoginTo: date('lastLoginTo'),
    page: int('page', 1, MAX_PAGE) ?? 1,
    pageSize: PAGE_SIZE_OPTIONS.find((s) => s === pageSize) ?? DEFAULT_PAGE_SIZE,
    sortBy: SORT_BY.find((s) => s === text('sortBy')),
    sortOrder: SORT_ORDER.find((s) => s === text('sortOrder')),
  };
}

/** Form state for the given params (numbers become strings, absent becomes ''). */
export function filtersFromParams(p: CandidateSearchParams): SearchFilters {
  return {
    minAge: p.minAge?.toString() ?? '',
    maxAge: p.maxAge?.toString() ?? '',
    gender: canonical(GENDER_OPTIONS, p.gender) ?? '',
    location: p.location ?? '',
    education: uniqueInOptionOrder((p.education ?? []).map((e) => canonical(EDUCATION_OPTIONS, e))),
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
    // Option order, not click order, so the same selection is always the same URL.
    education: f.education.length > 0 ? uniqueInOptionOrder(f.education) : undefined,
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

function toInt(value: string): number | undefined {
  if (value.trim() === '') return undefined;
  const n = Number(value);
  return Number.isInteger(n) ? n : undefined;
}

/** Case-insensitive lookup into a vocabulary; returns the canonical casing. */
function canonical<T extends string>(options: readonly T[], value: string | undefined): T | undefined {
  if (value === undefined) return undefined;
  const v = value.trim().toLowerCase();
  return options.find((o) => o.toLowerCase() === v);
}

function uniqueInOptionOrder(values: readonly (Education | undefined)[]): Education[] {
  return EDUCATION_OPTIONS.filter((e) => values.includes(e));
}

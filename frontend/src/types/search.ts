// Search-screen form state and constants.
//
// The education and gender vocabularies are NOT here: they come from
// GET /api/candidates/filter-options (useFilterOptions), so the backend's
// Domain/CandidateVocabulary.cs is the only copy.

export const PAGE_SIZE_OPTIONS = [10, 20, 50, 100] as const;
export const DEFAULT_PAGE_SIZE = 20;

/** Age bounds the API accepts (CandidateSearchQuery: [Range(0, 150)]). */
export const MIN_AGE = 0;
export const MAX_AGE = 150;

/**
 * The filter form as the user edits it. Text/number/date inputs hold strings
 * ('' = not set) so a half-typed value is never coerced behind the user's back.
 */
export interface SearchFilters {
  minAge: string;
  maxAge: string;
  /** A value from the API's gender vocabulary, or '' for any. */
  gender: string;
  location: string;
  /** Values from the API's education vocabulary (canonical casing once picked in the form). */
  education: string[];
  createdFrom: string;
  createdTo: string;
  lastLoginFrom: string;
  lastLoginTo: string;
}

export const EMPTY_FILTERS: SearchFilters = {
  minAge: '',
  maxAge: '',
  gender: '',
  location: '',
  education: [],
  createdFrom: '',
  createdTo: '',
  lastLoginFrom: '',
  lastLoginTo: '',
};

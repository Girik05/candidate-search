// Search-screen vocabularies and form state.

/**
 * Education checkboxes. Values are the CANONICAL casing the backend stores
 * (Domain/CandidateVocabulary.cs), so they can be sent as-is.
 */
export const EDUCATION_OPTIONS = ['B.Tech', 'M.Tech', 'MBA', 'MCA', 'PhD'] as const;
export type Education = (typeof EDUCATION_OPTIONS)[number];

/** Gender dropdown — the backend's gender vocabulary, canonical casing. */
export const GENDER_OPTIONS = ['Female', 'Male', 'Non-binary', 'Other', 'Prefer not to say'] as const;
export type Gender = (typeof GENDER_OPTIONS)[number];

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
  gender: Gender | '';
  location: string;
  education: Education[];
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

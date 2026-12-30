// TypeScript mirrors of the CandidateSearch.Api DTOs. Field names and
// nullability match the C# records exactly (System.Text.Json camelCases them).

/** Features/Auth/AuthDtos.cs — LoginRequest */
export interface LoginRequest {
  /** The organisation's slug, e.g. "alpha". Email is unique only per tenant. */
  tenant: string;
  email: string;
  password: string;
}

/** Features/Auth/AuthDtos.cs — AuthResponse(string Token, int ExpiresIn) */
export interface AuthResponse {
  token: string;
  /** Seconds. */
  expiresIn: number;
}

/**
 * Features/Candidates/CandidateSearchQuery.cs — the query-string parameters of
 * GET /api/candidates/search. Every one is optional; a filter applies only
 * when supplied.
 */
export interface CandidateSearchParams {
  minAge?: number;
  maxAge?: number;
  gender?: string;
  location?: string;
  /** Sent as ONE comma-separated parameter: education=B.Tech,MBA */
  education?: string[];
  /** yyyy-MM-dd, inclusive, UTC day */
  createdFrom?: string;
  createdTo?: string;
  lastLoginFrom?: string;
  lastLoginTo?: string;
  page?: number;
  pageSize?: number;
  /** string, as in the C# DTO: the API validates it (createdAt | lastLoginAt | age, any case) and 400s otherwise. */
  sortBy?: string;
  /** string, as in the C# DTO: asc | desc, any case; anything else is a 400. */
  sortOrder?: string;
}

/** The sortBy / sortOrder values the API accepts (CandidateSort.cs). */
export type SortBy = 'createdAt' | 'lastLoginAt' | 'age';
export type SortOrder = 'asc' | 'desc';

/** CandidateSearchItem(int Id, string? Name, int? Age, string? Education, string? Location, DateTime CreatedAt, DateTime? LastLoginAt) */
export interface CandidateSearchItem {
  id: number;
  name: string | null;
  age: number | null;
  education: string | null;
  location: string | null;
  /** ISO 8601, UTC */
  createdAt: string;
  /** ISO 8601, UTC; null = never logged in */
  lastLoginAt: string | null;
}

/** CandidateSearchResponse(int Page, int PageSize, int TotalCount, IReadOnlyList<CandidateSearchItem> Items) */
export interface CandidateSearchResponse {
  page: number;
  pageSize: number;
  totalCount: number;
  items: CandidateSearchItem[];
}

/** Features/Candidates/FilterOptionsResponse.cs — FilterOptionsResponse(IReadOnlyList<string> Educations, IReadOnlyList<string> Genders) */
export interface FilterOptionsResponse {
  /** Canonical education values, in display order. */
  educations: string[];
  /** Canonical gender values, in display order. */
  genders: string[];
}

/**
 * RFC 9457 problem details, as the API returns them: ProblemDetails (with the
 * traceId the API adds) or ValidationProblemDetails (with errors).
 */
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

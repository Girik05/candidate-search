// Runtime checks for JSON coming off the network. response.json() is untyped;
// these narrow `unknown` to the DTO types instead of casting.
import type {
  AuthResponse,
  CandidateSearchItem,
  CandidateSearchResponse,
  FilterOptionsResponse,
  ProblemDetails,
} from '../types/api';

type JsonObject = Record<string, unknown>;

const isObject = (v: unknown): v is JsonObject =>
  typeof v === 'object' && v !== null && !Array.isArray(v);
const isString = (v: unknown): v is string => typeof v === 'string';
const isNumber = (v: unknown): v is number => typeof v === 'number' && Number.isFinite(v);
const isStringOrNull = (v: unknown): v is string | null => v === null || isString(v);
const isNumberOrNull = (v: unknown): v is number | null => v === null || isNumber(v);

export function isAuthResponse(v: unknown): v is AuthResponse {
  return isObject(v) && isString(v.token) && isNumber(v.expiresIn);
}

function isCandidateSearchItem(v: unknown): v is CandidateSearchItem {
  return (
    isObject(v) &&
    isNumber(v.id) &&
    isStringOrNull(v.name) &&
    isNumberOrNull(v.age) &&
    isStringOrNull(v.education) &&
    isStringOrNull(v.location) &&
    isString(v.createdAt) &&
    isStringOrNull(v.lastLoginAt)
  );
}

export function isCandidateSearchResponse(v: unknown): v is CandidateSearchResponse {
  return (
    isObject(v) &&
    isNumber(v.page) &&
    isNumber(v.pageSize) &&
    isNumber(v.totalCount) &&
    Array.isArray(v.items) &&
    v.items.every(isCandidateSearchItem)
  );
}

export function isFilterOptionsResponse(v: unknown): v is FilterOptionsResponse {
  return (
    isObject(v) &&
    Array.isArray(v.educations) &&
    v.educations.every(isString) &&
    Array.isArray(v.genders) &&
    v.genders.every(isString)
  );
}

/** Picks the known problem+json fields out of an error body; null if it is not an object. */
export function toProblemDetails(v: unknown): ProblemDetails | null {
  if (!isObject(v)) return null;
  const p: ProblemDetails = {};
  if (isString(v.type)) p.type = v.type;
  if (isString(v.title)) p.title = v.title;
  if (isNumber(v.status)) p.status = v.status;
  if (isString(v.detail)) p.detail = v.detail;
  if (isString(v.instance)) p.instance = v.instance;
  if (isString(v.traceId)) p.traceId = v.traceId;
  if (isObject(v.errors)) {
    const errors: Record<string, string[]> = {};
    for (const [field, messages] of Object.entries(v.errors)) {
      if (Array.isArray(messages)) errors[field] = messages.filter(isString);
    }
    p.errors = errors;
  }
  return p;
}

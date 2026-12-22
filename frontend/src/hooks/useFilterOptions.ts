import { useEffect, useState } from 'react';
import { ApiError, isAbortError } from '../api/client';
import { getFilterOptions } from '../api/candidates';
import type { FilterOptionsResponse } from '../types/api';

export type FilterOptionsStatus =
  | { kind: 'loading' }
  | { kind: 'ready'; options: FilterOptionsResponse }
  | { kind: 'error'; message: string; retry: () => void };

type Settled = { attempt: number } & ({ ok: true; options: FilterOptionsResponse } | { ok: false; message: string });

/** Loads the filter vocabularies once per mount (and again on retry). */
export function useFilterOptions(): FilterOptionsStatus {
  const [attempt, setAttempt] = useState(0);
  const [settled, setSettled] = useState<Settled | null>(null);

  useEffect(() => {
    const controller = new AbortController();
    getFilterOptions(controller.signal).then(
      (options) => setSettled({ attempt, ok: true, options }),
      (error: unknown) => {
        if (isAbortError(error)) return;
        if (error instanceof ApiError && error.kind === 'unauthorized') return; // interceptor redirects
        setSettled({
          attempt,
          ok: false,
          message: error instanceof ApiError ? error.message : 'Could not load the filter options.',
        });
      },
    );
    return () => controller.abort();
  }, [attempt]);

  if (settled === null || settled.attempt !== attempt) return { kind: 'loading' };
  if (settled.ok) return { kind: 'ready', options: settled.options };
  return { kind: 'error', message: settled.message, retry: () => setAttempt((n) => n + 1) };
}

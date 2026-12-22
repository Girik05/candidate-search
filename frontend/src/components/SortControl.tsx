import { useId } from 'react';
import { knownSortBy, knownSortOrder } from '../lib/searchParams';
import type { SortBy, SortOrder } from '../types/api';

/** Every sortBy x sortOrder the API supports, worded for a recruiter. */
const SORT_CHOICES: readonly { sortBy: SortBy; sortOrder: SortOrder; label: string }[] = [
  { sortBy: 'createdAt', sortOrder: 'desc', label: 'Created: newest first' },
  { sortBy: 'createdAt', sortOrder: 'asc', label: 'Created: oldest first' },
  { sortBy: 'lastLoginAt', sortOrder: 'desc', label: 'Last login: most recent first' },
  { sortBy: 'lastLoginAt', sortOrder: 'asc', label: 'Last login: least recent first' },
  { sortBy: 'age', sortOrder: 'asc', label: 'Age: youngest first' },
  { sortBy: 'age', sortOrder: 'desc', label: 'Age: oldest first' },
];

/** The API's defaults (CandidateSort.cs): createdAt, desc. */
const DEFAULT_SORT_BY: SortBy = 'createdAt';
const DEFAULT_SORT_ORDER: SortOrder = 'desc';

interface SortControlProps {
  /** As in the URL — may be unknown, in which case the API's 400 is on screen. */
  sortBy: string | undefined;
  sortOrder: string | undefined;
  disabled?: boolean;
  /** undefined = the API default (kept out of the URL). */
  onChange: (sortBy: SortBy | undefined, sortOrder: SortOrder | undefined) => void;
}

export function SortControl({ sortBy, sortOrder, disabled = false, onChange }: SortControlProps) {
  const id = useId();
  const by = sortBy === undefined ? DEFAULT_SORT_BY : knownSortBy(sortBy);
  const order = sortOrder === undefined ? DEFAULT_SORT_ORDER : knownSortOrder(sortOrder);
  const current = by !== undefined && order !== undefined ? `${by}:${order}` : 'invalid';

  return (
    <label htmlFor={id} className="sort">
      Sort by
      <select
        id={id}
        value={current}
        disabled={disabled}
        onChange={(e) => {
          const choice = SORT_CHOICES.find((c) => `${c.sortBy}:${c.sortOrder}` === e.target.value);
          if (choice === undefined) return;
          const isDefault = choice.sortBy === DEFAULT_SORT_BY && choice.sortOrder === DEFAULT_SORT_ORDER;
          onChange(isDefault ? undefined : choice.sortBy, isDefault ? undefined : choice.sortOrder);
        }}
      >
        {current === 'invalid' && (
          <option value="invalid" disabled>
            Unrecognised sort in the link
          </option>
        )}
        {SORT_CHOICES.map((c) => (
          <option key={`${c.sortBy}:${c.sortOrder}`} value={`${c.sortBy}:${c.sortOrder}`}>
            {c.label}
          </option>
        ))}
      </select>
    </label>
  );
}

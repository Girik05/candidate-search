import { useId } from 'react';
import { PAGE_SIZE_OPTIONS } from '../types/search';

interface PaginationProps {
  page: number;
  pageSize: number;
  totalCount: number;
  /** While a request is in flight: the numbers on screen may be the previous result's. */
  disabled?: boolean;
  onPageChange: (page: number) => void;
  onPageSizeChange: (pageSize: number) => void;
}

/**
 * Prev/next are enabled from totalCount and pageSize — next is disabled on the
 * last page up front, not after fetching an empty page. Both are also disabled
 * while a request is in flight, so a double-click cannot compute "next" from a
 * page number that is about to change.
 */
export function Pagination({
  page,
  pageSize,
  totalCount,
  disabled = false,
  onPageChange,
  onPageSizeChange,
}: PaginationProps) {
  const id = useId();
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const first = totalCount === 0 ? 0 : (page - 1) * pageSize + 1;
  const last = Math.min(page * pageSize, totalCount);

  return (
    <nav className="pagination" aria-label="Pagination">
      <span className="summary">
        {totalCount === 0 ? 'No results' : `${first}–${last} of ${totalCount} candidates`}
      </span>
      <div className="pager">
        <button type="button" onClick={() => onPageChange(page - 1)} disabled={disabled || page <= 1}>
          ‹ Prev
        </button>
        <span aria-live="polite">
          Page {page} of {totalPages}
        </span>
        <button type="button" onClick={() => onPageChange(page + 1)} disabled={disabled || page >= totalPages}>
          Next ›
        </button>
      </div>
      <label htmlFor={`${id}-size`} className="page-size">
        Rows per page
        <select
          id={`${id}-size`}
          value={pageSize}
          disabled={disabled}
          onChange={(e) => onPageSizeChange(Number(e.target.value))}
        >
          {PAGE_SIZE_OPTIONS.map((s) => (
            <option key={s} value={s}>
              {s}
            </option>
          ))}
        </select>
      </label>
    </nav>
  );
}

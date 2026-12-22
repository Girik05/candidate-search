import type { ReactNode } from 'react';
import { formatDate, formatDateTime } from '../lib/format';
import type { CandidateSearchItem } from '../types/api';

/** What the table body shows. Every state is explicit: never a blank table. */
export type TableBody =
  | { kind: 'rows'; items: CandidateSearchItem[]; busy: boolean }
  | { kind: 'loading' }
  | { kind: 'empty' }
  | { kind: 'pastEnd'; onFirstPage: () => void }
  /** action: "Retry" for transient failures, "Reset filters" for a rejected search. */
  | { kind: 'error'; message: string; action: { label: string; onClick: () => void } };

const COLUMNS = 6;

export function ResultsTable({ body }: { body: TableBody }) {
  const busy = body.kind === 'loading' || (body.kind === 'rows' && body.busy);

  return (
    <div className={busy ? 'table-wrap busy' : 'table-wrap'} aria-busy={busy}>
      <table className="results">
        <thead>
          <tr>
            <th scope="col">Name</th>
            <th scope="col">Age</th>
            <th scope="col">Education</th>
            <th scope="col">Location</th>
            <th scope="col">Created (UTC)</th>
            <th scope="col">Last login (UTC)</th>
          </tr>
        </thead>
        <tbody>
          {body.kind === 'rows' &&
            body.items.map((c) => (
              <tr key={c.id}>
                <td>{c.name ?? '—'}</td>
                <td>{c.age ?? '—'}</td>
                <td>{c.education ?? '—'}</td>
                <td>{c.location ?? '—'}</td>
                <td>{formatDate(c.createdAt)}</td>
                <td>{c.lastLoginAt === null ? 'Never' : formatDateTime(c.lastLoginAt)}</td>
              </tr>
            ))}
          {body.kind === 'loading' && <StateRow>Loading candidates…</StateRow>}
          {body.kind === 'empty' && <StateRow>No candidates match your filters.</StateRow>}
          {body.kind === 'pastEnd' && (
            <StateRow>
              This page is past the end of the results.{' '}
              <button type="button" onClick={body.onFirstPage}>
                Go to first page
              </button>
            </StateRow>
          )}
          {body.kind === 'error' && (
            <StateRow alert>
              <strong>Search failed.</strong> {body.message}{' '}
              <button type="button" onClick={body.action.onClick}>
                {body.action.label}
              </button>
            </StateRow>
          )}
        </tbody>
      </table>
    </div>
  );
}

function StateRow({ children, alert = false }: { children: ReactNode; alert?: boolean }) {
  return (
    <tr>
      <td colSpan={COLUMNS} className={alert ? 'state-row error' : 'state-row'} role={alert ? 'alert' : undefined}>
        {children}
      </td>
    </tr>
  );
}

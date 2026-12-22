import { formatDate, formatDateTime } from '../lib/format';
import type { CandidateSearchItem } from '../types/api';

interface ResultsTableProps {
  items: CandidateSearchItem[];
}

export function ResultsTable({ items }: ResultsTableProps) {
  return (
    <div className="table-wrap">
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
          {items.map((c) => (
            <tr key={c.id}>
              <td>{c.name ?? '—'}</td>
              <td>{c.age ?? '—'}</td>
              <td>{c.education ?? '—'}</td>
              <td>{c.location ?? '—'}</td>
              <td>{formatDate(c.createdAt)}</td>
              <td>{c.lastLoginAt === null ? 'Never' : formatDateTime(c.lastLoginAt)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

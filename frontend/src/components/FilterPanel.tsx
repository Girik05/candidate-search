import { useId, type ChangeEvent, type FormEvent } from 'react';
import type { FilterOptionsStatus } from '../hooks/useFilterOptions';
import { sameValue } from '../lib/searchParams';
import { MAX_AGE, MIN_AGE, type SearchFilters } from '../types/search';

type TextField = 'location' | 'createdFrom' | 'createdTo' | 'lastLoginFrom' | 'lastLoginTo';

interface FilterPanelProps {
  filters: SearchFilters;
  /** Education / gender vocabularies from GET /api/candidates/filter-options. */
  options: FilterOptionsStatus;
  /** Client-side validation problem with the current filters, if any. */
  validationMessage: string | null;
  /** A change that may search as soon as typing pauses (debounced). */
  onChange: (next: SearchFilters) => void;
  /** A change that must NOT search yet (an age being typed: "3" on the way to "30"). */
  onDraftChange: (next: SearchFilters) => void;
  /** Apply the draft now (an age input lost focus). */
  onCommit: () => void;
  onSearch: () => void;
  onReset: () => void;
}

export function FilterPanel({
  filters,
  options,
  validationMessage,
  onChange,
  onDraftChange,
  onCommit,
  onSearch,
  onReset,
}: FilterPanelProps) {
  const id = useId();
  const vocab = options.kind === 'ready' ? options.options : null;

  const setText = (field: TextField) => (e: ChangeEvent<HTMLInputElement>) =>
    onChange({ ...filters, [field]: e.target.value });

  // Ages search on blur (or Enter / Search), never per keystroke.
  const setAge = (field: 'minAge' | 'maxAge') => (e: ChangeEvent<HTMLInputElement>) =>
    onDraftChange({ ...filters, [field]: e.target.value });

  const setGender = (e: ChangeEvent<HTMLSelectElement>) => onChange({ ...filters, gender: e.target.value });

  const isChecked = (value: string) => filters.education.some((e) => sameValue(e, value));

  // The new selection, in the API's display order and canonical casing, so the
  // same choice always produces the same URL whatever the click order.
  const toggleEducation = (value: string) => {
    if (vocab === null) return;
    onChange({
      ...filters,
      education: vocab.educations.filter((e) => (e === value ? !isChecked(e) : isChecked(e))),
    });
  };

  // The dropdown shows the canonical spelling of the current value; a value the
  // API does not know (e.g. from an edited URL) is shown as such.
  const genderValue = vocab?.genders.find((g) => sameValue(g, filters.gender)) ?? filters.gender;
  const genderUnknown = vocab !== null && filters.gender !== '' && !vocab.genders.includes(genderValue);

  const handleSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    onSearch();
  };

  return (
    <form className="filters" onSubmit={handleSubmit} aria-label="Search filters" noValidate>
      <fieldset>
        <legend>Age</legend>
        <div className="row">
          <input
            type="number"
            inputMode="numeric"
            min={MIN_AGE}
            max={MAX_AGE}
            placeholder="Min"
            aria-label="Minimum age"
            value={filters.minAge}
            onChange={setAge('minAge')}
            onBlur={onCommit}
          />
          <span aria-hidden="true">–</span>
          <input
            type="number"
            inputMode="numeric"
            min={MIN_AGE}
            max={MAX_AGE}
            placeholder="Max"
            aria-label="Maximum age"
            value={filters.maxAge}
            onChange={setAge('maxAge')}
            onBlur={onCommit}
          />
        </div>
      </fieldset>

      <label htmlFor={`${id}-gender`}>Gender</label>
      <select id={`${id}-gender`} value={genderValue} onChange={setGender} disabled={vocab === null}>
        <option value="">{vocab === null ? 'Loading…' : 'Any'}</option>
        {vocab?.genders.map((g) => (
          <option key={g} value={g}>
            {g}
          </option>
        ))}
        {genderUnknown && <option value={genderValue}>{genderValue} (not recognised)</option>}
      </select>

      <label htmlFor={`${id}-location`}>Location</label>
      <input
        id={`${id}-location`}
        type="text"
        placeholder="e.g. Kochi"
        value={filters.location}
        onChange={setText('location')}
      />

      <fieldset>
        <legend>Education</legend>
        {options.kind === 'loading' && <p className="muted small">Loading options…</p>}
        {options.kind === 'error' && (
          <p className="field-error" role="alert">
            Could not load filter options: {options.message}{' '}
            <button type="button" onClick={options.retry}>
              Retry
            </button>
          </p>
        )}
        {vocab !== null && (
          <div className="checks">
            {vocab.educations.map((e) => (
              <label key={e} className="check">
                <input type="checkbox" checked={isChecked(e)} onChange={() => toggleEducation(e)} />
                {e}
              </label>
            ))}
          </div>
        )}
      </fieldset>

      <fieldset>
        <legend>Created (UTC days)</legend>
        <div className="row">
          <input type="date" aria-label="Created from" value={filters.createdFrom} onChange={setText('createdFrom')} />
          <span aria-hidden="true">–</span>
          <input type="date" aria-label="Created to" value={filters.createdTo} onChange={setText('createdTo')} />
        </div>
      </fieldset>

      <fieldset>
        <legend>Last login (UTC days)</legend>
        <div className="row">
          <input
            type="date"
            aria-label="Last login from"
            value={filters.lastLoginFrom}
            onChange={setText('lastLoginFrom')}
          />
          <span aria-hidden="true">–</span>
          <input
            type="date"
            aria-label="Last login to"
            value={filters.lastLoginTo}
            onChange={setText('lastLoginTo')}
          />
        </div>
      </fieldset>

      {validationMessage !== null && (
        <p className="field-error" role="alert">
          {validationMessage}
        </p>
      )}

      <div className="actions">
        <button type="submit" className="primary">
          Search
        </button>
        <button type="button" onClick={onReset}>
          Reset
        </button>
      </div>
    </form>
  );
}

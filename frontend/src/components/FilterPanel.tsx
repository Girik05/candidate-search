import { useId, type ChangeEvent, type FormEvent } from 'react';
import {
  EDUCATION_OPTIONS,
  GENDER_OPTIONS,
  MAX_AGE,
  MIN_AGE,
  type Education,
  type SearchFilters,
} from '../types/search';

type TextField = 'minAge' | 'maxAge' | 'location' | 'createdFrom' | 'createdTo' | 'lastLoginFrom' | 'lastLoginTo';

interface FilterPanelProps {
  filters: SearchFilters;
  /** Client-side validation problem with the current filters, if any. */
  validationMessage: string | null;
  onChange: (next: SearchFilters) => void;
  onSearch: () => void;
  onReset: () => void;
}

export function FilterPanel({ filters, validationMessage, onChange, onSearch, onReset }: FilterPanelProps) {
  const id = useId();

  const setText = (field: TextField) => (e: ChangeEvent<HTMLInputElement>) =>
    onChange({ ...filters, [field]: e.target.value });

  const setGender = (e: ChangeEvent<HTMLSelectElement>) =>
    onChange({ ...filters, gender: GENDER_OPTIONS.find((g) => g === e.target.value) ?? '' });

  const toggleEducation = (value: Education) =>
    onChange({
      ...filters,
      education: filters.education.includes(value)
        ? filters.education.filter((e) => e !== value)
        : [...filters.education, value],
    });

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
            onChange={setText('minAge')}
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
            onChange={setText('maxAge')}
          />
        </div>
      </fieldset>

      <label htmlFor={`${id}-gender`}>Gender</label>
      <select id={`${id}-gender`} value={filters.gender} onChange={setGender}>
        <option value="">Any</option>
        {GENDER_OPTIONS.map((g) => (
          <option key={g} value={g}>
            {g}
          </option>
        ))}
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
        <div className="checks">
          {EDUCATION_OPTIONS.map((e) => (
            <label key={e} className="check">
              <input type="checkbox" checked={filters.education.includes(e)} onChange={() => toggleEducation(e)} />
              {e}
            </label>
          ))}
        </div>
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

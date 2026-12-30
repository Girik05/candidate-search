import path from 'node:path';

/** Test-only ports, separate from the dev servers (5173 / 5000). */
export const APP_URL = 'http://localhost:5174';
export const API_URL = 'http://localhost:5055';

export const API_DIR = path.resolve(import.meta.dirname, '../../../src/CandidateSearch.Api');
export const SEED_FILE = path.resolve(import.meta.dirname, '../../../seed/seed.sql');

/** The seeded caller (seed/seed.sql). */
export const USER = { tenant: 'alpha', email: 'user@example.com', password: 'Password@123', name: 'Caller Self' } as const;

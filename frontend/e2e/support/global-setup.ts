import { execFileSync } from 'node:child_process';
import { API_DIR, SEED_FILE } from './env.ts';

/**
 * Before any test: build the API (tests run the compiled DLL so they can stop
 * and restart it), and load the committed seed so the expected rows exist.
 * PostgreSQL connection for the seed comes from the standard PG* variables,
 * defaulting to the docker-compose values. Set E2E_SKIP_SEED=1 to skip it.
 */
export default function globalSetup(): void {
  execFileSync('dotnet', ['build', '--nologo', '-v', 'quiet'], { cwd: API_DIR, stdio: 'inherit' });

  if (process.env.E2E_SKIP_SEED === '1') return;
  try {
    execFileSync(
      'psql',
      ['-v', 'ON_ERROR_STOP=1', '-q', '-o', '/dev/null', '-f', SEED_FILE],
      {
        stdio: ['ignore', 'ignore', 'inherit'],
        env: {
          ...process.env,
          PGHOST: process.env.PGHOST ?? 'localhost',
          PGPORT: process.env.PGPORT ?? '5432',
          PGUSER: process.env.PGUSER ?? 'postgres',
          PGPASSWORD: process.env.PGPASSWORD ?? 'postgres',
          PGDATABASE: process.env.PGDATABASE ?? 'candidate_search',
        },
      },
    );
  } catch (error) {
    throw new Error(
      `Seeding failed (${error instanceof Error ? error.message : String(error)}). ` +
        'Is PostgreSQL running with the schema applied (dotnet ef database update)? ' +
        'Set PGHOST/PGUSER/PGPASSWORD/PGDATABASE if not using the defaults, or E2E_SKIP_SEED=1 if already seeded.',
    );
  }
}

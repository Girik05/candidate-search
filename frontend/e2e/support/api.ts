import { spawn, type ChildProcess } from 'node:child_process';
import { API_DIR, API_URL, APP_URL } from './env.ts';

/**
 * The API process under test. The suite owns it so it can stop it mid-session
 * (network-failure test) and restart it with a 5-second token lifetime
 * (expiry test).
 */
let api: ChildProcess | null = null;

export async function startApi(extraEnv: Record<string, string> = {}): Promise<void> {
  await stopApi();
  if (await isUp()) {
    throw new Error(`Something is already listening on ${API_URL}; the e2e suite needs that port for its own API.`);
  }
  api = spawn('dotnet', ['bin/Debug/net10.0/CandidateSearch.Api.dll', '--urls', API_URL], {
    cwd: API_DIR,
    stdio: 'ignore',
    env: {
      ...process.env,
      ASPNETCORE_ENVIRONMENT: 'Development',
      // Allow exactly the test frontend's origin — no wildcard.
      Cors__Origins__0: APP_URL,
      ...extraEnv,
    },
  });
  const deadline = Date.now() + 60_000;
  while (Date.now() < deadline) {
    if (await isUp()) return;
    await new Promise((r) => setTimeout(r, 500));
  }
  throw new Error(`The API did not start on ${API_URL} within 60 s.`);
}

export async function stopApi(): Promise<void> {
  const proc = api;
  api = null;
  if (proc === null || proc.exitCode !== null) return;
  const exited = new Promise<void>((resolve) => proc.once('exit', () => resolve()));
  proc.kill('SIGTERM');
  await exited;
}

/** Up = answering requests (an unauthenticated call to a protected endpoint is a 401). */
async function isUp(): Promise<boolean> {
  try {
    return (await fetch(`${API_URL}/api/candidates/me`)).status === 401;
  } catch {
    return false;
  }
}

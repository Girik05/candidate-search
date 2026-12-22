// JWT storage. localStorage so a session survives a refresh and a shared
// search link opened in a new tab; mirrored in memory so the app still works
// for the current page if storage is unavailable (private mode, blocked).
const STORAGE_KEY = 'candidateSearch.token';

let memoryToken: string | null = null;

export function getToken(): string | null {
  if (memoryToken !== null) return memoryToken;
  try {
    memoryToken = window.localStorage.getItem(STORAGE_KEY);
  } catch {
    // storage unavailable: memory only
  }
  return memoryToken;
}

export function setToken(token: string): void {
  memoryToken = token;
  try {
    window.localStorage.setItem(STORAGE_KEY, token);
  } catch {
    // storage unavailable: memory only
  }
}

export function clearToken(): void {
  memoryToken = null;
  try {
    window.localStorage.removeItem(STORAGE_KEY);
  } catch {
    // storage unavailable: nothing to clear
  }
}

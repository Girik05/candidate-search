/**
 * API base URL from VITE_API_BASE_URL (see .env.example). Never a literal in
 * code. null when unset, so the app can show a configuration message instead
 * of failing with a blank page.
 */
const raw = import.meta.env.VITE_API_BASE_URL?.trim() ?? '';

export const API_BASE_URL: string | null = raw === '' ? null : raw.replace(/\/+$/, '');

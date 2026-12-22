// What the login screen is told when the app sends the user there.

export type LoginReason = 'required' | 'expired' | 'invalid' | 'signedOut';

export interface LoginState {
  reason?: LoginReason;
  /** Path + query to return to after logging in (e.g. a shared search link). */
  from?: string;
}

const REASONS: readonly LoginReason[] = ['required', 'expired', 'invalid', 'signedOut'];

/** Router location state is untyped; read it defensively. */
export function readLoginState(state: unknown): LoginState {
  if (typeof state !== 'object' || state === null) return {};
  const result: LoginState = {};
  if ('reason' in state) result.reason = REASONS.find((r) => r === state.reason);
  if ('from' in state && typeof state.from === 'string' && state.from.startsWith('/')) result.from = state.from;
  return result;
}

export const LOGIN_MESSAGES: Record<LoginReason, string> = {
  required: 'Please log in to continue.',
  expired: 'Your session has expired. Please log in again.',
  invalid: 'Your session is no longer valid. Please log in again.',
  signedOut: 'You have been logged out.',
};

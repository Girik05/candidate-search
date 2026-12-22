import type { ReactNode } from 'react';
import { Navigate, useLocation } from 'react-router';
import type { LoginState } from '../auth/loginState';
import { getToken } from '../auth/token';

/** Sends a visitor without a token to /login, remembering where they were going. */
export function RequireAuth({ children }: { children: ReactNode }) {
  const location = useLocation();
  if (getToken() === null) {
    const state: LoginState = { reason: 'required', from: `${location.pathname}${location.search}` };
    return <Navigate to="/login" replace state={state} />;
  }
  return children;
}

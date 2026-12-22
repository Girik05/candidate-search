import { useEffect } from 'react';
import { useNavigate } from 'react-router';
import { setUnauthorizedHandler } from '../api/client';
import type { LoginState } from '../auth/loginState';

/**
 * Connects the API client's 401 interceptor to the router, once, for the whole
 * app. The interceptor (api/client.ts) decides the session is over and clears
 * the token; this only performs the navigation, carrying the reason so the
 * login screen can say "your session expired" rather than "please log in".
 */
export function UnauthorizedRedirect() {
  const navigate = useNavigate();

  useEffect(() => {
    setUnauthorizedHandler((reason) => {
      const state: LoginState = { reason, from: `${window.location.pathname}${window.location.search}` };
      navigate('/login', { replace: true, state });
    });
    return () => setUnauthorizedHandler(null);
  }, [navigate]);

  return null;
}

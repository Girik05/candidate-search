import { useState, type FormEvent } from 'react';
import { useLocation, useNavigate } from 'react-router';
import { login } from '../api/auth';
import { ApiError } from '../api/client';
import { LOGIN_MESSAGES, readLoginState } from '../auth/loginState';
import { setToken } from '../auth/token';

export default function Login() {
  const navigate = useNavigate();
  const location = useLocation();
  const { reason, from } = readLoginState(location.state);

  const [tenant, setTenant] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    setError(null);
    setSubmitting(true);
    try {
      const { token } = await login({ tenant: tenant.trim(), email: email.trim(), password });
      setToken(token);
      navigate(from ?? '/search', { replace: true });
    } catch (err) {
      // The API's own problem+json message (e.g. "Organisation, email or
      // password is incorrect."), or a readable fallback when there is no
      // response at all.
      setError(
        err instanceof ApiError
          ? err.message
          : 'Could not reach the server. Check that the API is running and try again.',
      );
      setSubmitting(false);
    }
  }

  return (
    <main className="login">
      <form className="card" onSubmit={handleSubmit} noValidate>
        <h1>Candidate search</h1>
        <p className="muted">Log in to search candidates.</p>

        {reason !== undefined && error === null && (
          <p className={reason === 'signedOut' ? 'notice' : 'notice warn'} role="status">
            {LOGIN_MESSAGES[reason]}
          </p>
        )}
        {error !== null && (
          <p className="notice error" role="alert">
            {error}
          </p>
        )}

        <label htmlFor="tenant">Organisation</label>
        <input
          id="tenant"
          type="text"
          autoComplete="organization"
          placeholder="e.g. alpha"
          value={tenant}
          onChange={(e) => setTenant(e.target.value)}
          required
        />

        <label htmlFor="email">Email</label>
        <input
          id="email"
          type="email"
          autoComplete="username"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          required
        />

        <label htmlFor="password">Password</label>
        <input
          id="password"
          type="password"
          autoComplete="current-password"
          value={password}
          onChange={(e) => setPassword(e.target.value)}
          required
        />

        <button type="submit" className="primary" disabled={submitting}>
          {submitting ? 'Logging in…' : 'Login'}
        </button>
      </form>
    </main>
  );
}

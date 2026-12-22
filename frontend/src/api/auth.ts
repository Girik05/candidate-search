import type { AuthResponse, LoginRequest } from '../types/api';
import { request } from './client';
import { isAuthResponse } from './guards';

/** POST /api/auth/login. Rejects with ApiError carrying the API's message on 400/401. */
export function login(credentials: LoginRequest): Promise<AuthResponse> {
  return request('/api/auth/login', {
    method: 'POST',
    body: credentials,
    validate: isAuthResponse,
  });
}

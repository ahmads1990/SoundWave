import { cleanup, render, screen, waitFor } from '@testing-library/react';
import React from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { authService } from '../services/authService';
import { tokenStorage } from '../utils/tokenStorage';
import { AuthProvider, useAuth } from './AuthContext';

vi.mock('../services/authService', () => ({
  authService: {
    login: vi.fn(),
    register: vi.fn(),
    logout: vi.fn(),
    getProfile: vi.fn(),
    refreshTokens: vi.fn(),
  },
}));

function makeJwt(expOffsetSeconds: number): string {
  const header = btoa(JSON.stringify({ alg: 'HS256', typ: 'JWT' }));
  const payload = btoa(
    JSON.stringify({
      sub: 'user-1',
      email: 'listener@soundwave.test',
      role: 'Listener',
      exp: Math.floor(Date.now() / 1000) + expOffsetSeconds,
    })
  );
  return `${header}.${payload}.sig`;
}

const Probe: React.FC = () => {
  const { isAuthenticated, isLoading, user } = useAuth();
  if (isLoading) return <span>loading</span>;
  return (
    <div>
      <span data-testid="auth">{String(isAuthenticated)}</span>
      <span data-testid="email">{user?.email ?? ''}</span>
    </div>
  );
};

describe('AuthProvider startup hydration', () => {
  beforeEach(() => {
    localStorage.clear();
    vi.clearAllMocks();
  });

  afterEach(() => {
    cleanup();
  });

  it('refreshes an expired access token on startup when a refresh token is stored', async () => {
    const expiredJwt = makeJwt(-60);
    const freshJwt = makeJwt(900);

    tokenStorage.setUser({
      id: 'user-1',
      email: 'listener@soundwave.test',
      userName: 'listener',
      role: 'Listener',
      isEmailVerified: true,
    });
    tokenStorage.setTokens(expiredJwt, 'stored-refresh-token');

    vi.mocked(authService.refreshTokens).mockResolvedValueOnce({
      jwtToken: freshJwt,
      refreshToken: 'new-refresh-token',
    });
    vi.mocked(authService.getProfile).mockResolvedValueOnce({
      id: 'profile-1',
      userId: 'user-1',
      firstName: 'Test',
      lastName: 'Listener',
      displayName: 'listener',
      email: 'listener@soundwave.test',
    });

    render(
      <AuthProvider>
        <Probe />
      </AuthProvider>
    );

    await waitFor(() => {
      expect(screen.getByTestId('auth').textContent).toBe('true');
    });

    expect(authService.refreshTokens).toHaveBeenCalledWith('user-1', 'stored-refresh-token');
    expect(tokenStorage.getAccessToken()).toBe(freshJwt);
    expect(tokenStorage.getRefreshToken()).toBe('new-refresh-token');
  });

  it('clears stored tokens when startup refresh fails', async () => {
    const expiredJwt = makeJwt(-60);
    tokenStorage.setUser({
      id: 'user-1',
      email: 'listener@soundwave.test',
      userName: 'listener',
      role: 'Listener',
      isEmailVerified: true,
    });
    tokenStorage.setTokens(expiredJwt, 'bad-refresh-token');

    vi.mocked(authService.refreshTokens).mockRejectedValueOnce(new Error('Invalid token'));

    render(
      <AuthProvider>
        <Probe />
      </AuthProvider>
    );

    await waitFor(() => {
      expect(screen.getByTestId('auth').textContent).toBe('false');
    });

    expect(tokenStorage.getAccessToken()).toBeNull();
    expect(tokenStorage.getRefreshToken()).toBeNull();
  });
});

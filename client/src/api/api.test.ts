import axios, { AxiosError, AxiosHeaders, InternalAxiosRequestConfig } from 'axios';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStorage } from '../utils/tokenStorage';
import { api } from './api';

describe('api 401 refresh interceptor', () => {
  const originalAdapter = api.defaults.adapter;

  beforeEach(() => {
    localStorage.clear();
    tokenStorage.setUser({
      id: 'user-1',
      email: 'listener@soundwave.test',
      userName: 'listener',
      role: 'Listener',
      isEmailVerified: true,
    });
    tokenStorage.setTokens('expired-jwt', 'refresh-1');
  });

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
    vi.restoreAllMocks();
  });

  it('queues concurrent 401 requests behind a single refresh call and retries with the new JWT', async () => {
    let callCount = 0;
    api.defaults.adapter = async (config: InternalAxiosRequestConfig) => {
      callCount += 1;
      const auth = config.headers?.Authorization;
      if (auth === 'Bearer fresh-jwt') {
        return {
          data: { ok: true },
          status: 200,
          statusText: 'OK',
          headers: {},
          config,
        };
      }

      throw new AxiosError('Unauthorized', '401', config, null, {
        status: 401,
        statusText: 'Unauthorized',
        headers: new AxiosHeaders(),
        config,
        data: {},
      });
    };

    const postSpy = vi.spyOn(axios, 'post').mockResolvedValueOnce({
      data: { data: { jwtToken: 'fresh-jwt', refreshToken: 'refresh-2' } },
    });

    const [res1, res2] = await Promise.all([api.get('/v1/library'), api.get('/v1/profile')]);

    expect(res1.status).toBe(200);
    expect(res2.status).toBe(200);
    expect(postSpy).toHaveBeenCalledTimes(1);
    expect(callCount).toBe(4);
    expect(tokenStorage.getAccessToken()).toBe('fresh-jwt');
    expect(tokenStorage.getRefreshToken()).toBe('refresh-2');
  });

  it('rejects queued requests and clears tokens when refresh response omits jwtToken', async () => {
    api.defaults.adapter = async (config: InternalAxiosRequestConfig) => {
      throw new AxiosError('Unauthorized', '401', config, null, {
        status: 401,
        statusText: 'Unauthorized',
        headers: new AxiosHeaders(),
        config,
        data: {},
      });
    };

    vi.spyOn(axios, 'post').mockResolvedValueOnce({ data: { data: {} } });

    await expect(Promise.all([api.get('/v1/a'), api.get('/v1/b')])).rejects.toThrow(
      'Refresh response did not include an access token'
    );

    expect(tokenStorage.getAccessToken()).toBeNull();
    expect(tokenStorage.getRefreshToken()).toBeNull();
  });
});

import { afterEach, describe, expect, it, vi } from 'vitest';
import { api } from '../api/api';
import { resolvePlaylistUrl, streamingService } from './streamingService';

describe('streamingService', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllEnvs();
  });

  describe('startPlayback', () => {
    it('posts to the playbacks endpoint via the shared api client and unwraps the response', async () => {
      const payload = {
        playbackId: 'pb-123',
        playlistUrl: '/api/v1/streaming/playbacks/pb-123/playlist.m3u8',
        isPreview: false,
        countAfterSeconds: 30,
      };

      const postSpy = vi.spyOn(api, 'post').mockResolvedValueOnce({
        data: { isSuccess: true, data: payload },
      });

      const result = await streamingService.startPlayback('track-42');

      expect(postSpy).toHaveBeenCalledWith('/v1/streaming/tracks/track-42/playbacks');
      expect(result).toEqual(payload);
    });

    it('throws when the response does not contain playback data', async () => {
      vi.spyOn(api, 'post').mockResolvedValueOnce({
        data: { isSuccess: false, message: 'Track not found' },
      });

      await expect(streamingService.startPlayback('missing')).rejects.toThrow('Track not found');
    });
  });

  describe('resolvePlaylistUrl', () => {
    it('joins a relative playlist path to the VITE_API_URL origin when absolute', () => {
      vi.stubEnv('VITE_API_URL', 'http://localhost:5278/api');

      expect(resolvePlaylistUrl('/api/v1/streaming/playbacks/pb-1/playlist.m3u8')).toBe(
        'http://localhost:5278/api/v1/streaming/playbacks/pb-1/playlist.m3u8'
      );
    });

    it('keeps the playlist URL relative when VITE_API_URL is /api or unset', () => {
      const path = '/api/v1/streaming/playbacks/pb-1/playlist.m3u8';

      vi.stubEnv('VITE_API_URL', '/api');
      expect(resolvePlaylistUrl(path)).toBe(path);

      vi.stubEnv('VITE_API_URL', '');
      expect(resolvePlaylistUrl(path)).toBe(path);
    });

    it('returns an already-absolute playlist URL unchanged', () => {
      vi.stubEnv('VITE_API_URL', 'http://localhost:5278/api');
      const absolute = 'https://cdn.example.com/stream/playlist.m3u8';

      expect(resolvePlaylistUrl(absolute)).toBe(absolute);
    });
  });
});

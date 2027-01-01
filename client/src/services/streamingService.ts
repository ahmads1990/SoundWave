import { api } from '../api/api';
import { ApiResponse } from '../types/common.types';

export interface StartPlaybackResponse {
  playbackId: string;
  playlistUrl: string;
  isPreview: boolean;
  countAfterSeconds: number | null;
}

export function resolvePlaylistUrl(playlistUrl: string): string {
  if (/^https?:\/\//i.test(playlistUrl)) {
    return playlistUrl;
  }

  const configuredApiUrl = import.meta.env.VITE_API_URL;
  if (!configuredApiUrl || !/^https?:\/\//i.test(configuredApiUrl)) {
    return playlistUrl;
  }

  const origin = new URL(configuredApiUrl).origin;
  const normalizedPath = playlistUrl.startsWith('/') ? playlistUrl : `/${playlistUrl}`;
  return `${origin}${normalizedPath}`;
}

export const streamingService = {
  startPlayback: async (trackId: string): Promise<StartPlaybackResponse> => {
    const response = await api.post<ApiResponse<StartPlaybackResponse>>(
      `/v1/streaming/tracks/${trackId}/playbacks`
    );
    if (!response.data.data) {
      throw new Error(response.data.message || 'Failed to start playback');
    }
    return response.data.data;
  },
};

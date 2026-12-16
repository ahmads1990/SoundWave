import { api } from '../api/api';
import {
  CreatePlaylistRequest,
  EditPlaylistRequest,
  LibraryItemDto,
  PlaylistDetailDto,
  PublicPlaylistSummaryDto,
} from '../types/catalog.types';
import { ApiResponse, PaginatedRequest, PaginatedResponse } from '../types/common.types';

export const playlistService = {
  getLibrary: async (params?: { type?: number; sortBy?: number }): Promise<LibraryItemDto[]> => {
    const response = await api.get<ApiResponse<LibraryItemDto[]>>('/v1/library', { params });
    return response.data.data || [];
  },

  getPublicPlaylists: async (
    params?: PaginatedRequest
  ): Promise<PaginatedResponse<PublicPlaylistSummaryDto>> => {
    const response = await api.get<ApiResponse<PaginatedResponse<PublicPlaylistSummaryDto>>>(
      '/v1/playlists/public',
      { params }
    );
    return (
      response.data.data || {
        items: [],
        pageIndex: 0,
        pageSize: params?.pageSize ?? 20,
        totalCount: 0,
        totalPages: 0,
        hasPreviousPage: false,
        hasNextPage: false,
      }
    );
  },

  getPlaylist: async (playlistId: string): Promise<PlaylistDetailDto> => {
    const response = await api.get<ApiResponse<PlaylistDetailDto>>(`/v1/playlists/${playlistId}`);
    if (!response.data.data) throw new Error(response.data.message || 'Playlist not found');
    return response.data.data;
  },

  getLikedSongsPlaylist: async (): Promise<PlaylistDetailDto> => {
    const response = await api.get<ApiResponse<PlaylistDetailDto>>('/v1/playlists/liked-songs');
    if (!response.data.data) throw new Error(response.data.message || 'Liked songs playlist not found');
    return response.data.data;
  },

  createPlaylist: async (data: CreatePlaylistRequest): Promise<string> => {
    const response = await api.post<ApiResponse<string>>('/v1/playlists', data);
    if (!response.data.data) throw new Error(response.data.message || 'Failed to create playlist');
    return response.data.data;
  },

  editPlaylist: async (playlistId: string, data: EditPlaylistRequest): Promise<string> => {
    const response = await api.put<ApiResponse<string>>(`/v1/playlists/${playlistId}`, data);
    if (!response.data.data) throw new Error(response.data.message || 'Failed to update playlist');
    return response.data.data;
  },

  deletePlaylist: async (playlistId: string): Promise<string> => {
    const response = await api.delete<ApiResponse<string>>(`/v1/playlists/${playlistId}`);
    if (!response.data.data) throw new Error(response.data.message || 'Failed to delete playlist');
    return response.data.data;
  },

  removeTrackFromPlaylist: async (playlistId: string, trackId: string): Promise<void> => {
    await api.delete(`/v1/playlists/${playlistId}/tracks/${trackId}`);
  },

  likeAlbum: async (albumId: string): Promise<void> => {
    await api.post(`/v1/playlists/likes/albums/${albumId}`);
  },

  unlikeAlbum: async (albumId: string): Promise<void> => {
    await api.delete(`/v1/playlists/likes/albums/${albumId}`);
  },

  likePlaylist: async (playlistId: string): Promise<void> => {
    await api.post(`/v1/playlists/likes/${playlistId}`);
  },

  unlikePlaylist: async (playlistId: string): Promise<void> => {
    await api.delete(`/v1/playlists/likes/${playlistId}`);
  },

  likeTrack: async (trackId: string): Promise<void> => {
    await api.post(`/v1/playlists/likes/tracks/${trackId}`);
  },

  unlikeTrack: async (trackId: string): Promise<void> => {
    await api.delete(`/v1/playlists/likes/tracks/${trackId}`);
  },

  uploadPlaylistCover: async (playlistId: string, file: File): Promise<string> => {
    const formData = new FormData();
    formData.append('file', file);
    const response = await api.post<ApiResponse<{ fileId: string; url: string; sizeBytes: number }>>(
      `/v1/playlists/${playlistId}/cover`,
      formData,
      {
        headers: { 'Content-Type': 'multipart/form-data' },
      }
    );
    const url = response.data.data?.url;
    if (!url) throw new Error(response.data.message || 'Failed to upload playlist cover');
    return url;
  },
};

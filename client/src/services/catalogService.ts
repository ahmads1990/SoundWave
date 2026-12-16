import axios from 'axios';
import { api } from '../api/api';
import {
  AlbumDetailsDto,
  AlbumSummaryDto,
  ArtistProfileDto,
  BatchCreateTracksRequest,
  BatchCreateTracksResponse,
  CreateAlbumRequest,
  CreateSingleRequest,
  CreateSingleResponse,
  CreateTrackRequest,
  CreateTrackResponse,
  EditAlbumRequest,
  GenreDto,
  GetTrackUploadUrlRequest,
  MyReleasesResponse,
  TrackStatusResponse,
  TrackUploadUrlResponse,
  UpdateArtistProfileRequest,
  UpdateTrackRequest,
} from '../types/catalog.types';
import { ApiResponse, PaginatedRequest, PaginatedResponse } from '../types/common.types';

const emptyPage = <T>(pageSize = 20): PaginatedResponse<T> => ({
  items: [],
  pageIndex: 0,
  pageSize,
  totalCount: 0,
  totalPages: 0,
  hasPreviousPage: false,
  hasNextPage: false,
});

export const catalogService = {
  getGenres: async (params?: PaginatedRequest): Promise<PaginatedResponse<GenreDto>> => {
    const response = await api.get<ApiResponse<PaginatedResponse<GenreDto>>>('/v1/catalog/genres', {
      params,
    });
    return response.data.data || emptyPage<GenreDto>(params?.pageSize ?? 50);
  },

  getArtistProfile: async (id: string): Promise<ArtistProfileDto> => {
    const response = await api.get<ApiResponse<ArtistProfileDto>>(`/v1/catalog/artists/${id}`);
    if (!response.data.data) throw new Error('Artist not found');
    return response.data.data;
  },

  applyForArtist: async (stageName: string, bio?: string): Promise<void> => {
    await api.post('/v1/catalog/artists/apply', { stageName, bio });
  },

  getMyArtistStatus: async (): Promise<{ status: string; rejectionReason?: string }> => {
    const response = await api.get<ApiResponse<{ status: string; rejectionReason?: string }>>(
      '/v1/catalog/artists/applications/my'
    );
    return response.data.data || { status: 'None' };
  },

  getMyReleases: async (): Promise<MyReleasesResponse> => {
    const response = await api.get<ApiResponse<MyReleasesResponse>>('/v1/catalog/artists/me/releases');
    if (!response.data.data) throw new Error(response.data.message || 'Failed to load studio releases');
    return response.data.data;
  },

  updateArtistProfile: async (data: UpdateArtistProfileRequest): Promise<string> => {
    const response = await api.put<ApiResponse<string>>('/v1/catalog/artists/me', data);
    if (!response.data.data) throw new Error(response.data.message || 'Failed to update artist profile');
    return response.data.data;
  },

  getAlbum: async (albumId: string): Promise<AlbumDetailsDto> => {
    const response = await api.get<ApiResponse<AlbumDetailsDto>>(`/v1/catalog/albums/${albumId}`);
    if (!response.data.data) throw new Error(response.data.message || 'Album not found');
    return response.data.data;
  },

  getNewReleases: async (params?: {
    pageIndex?: number;
    pageSize?: number;
    genreId?: number;
    albumType?: number;
    daysOld?: number;
  }): Promise<PaginatedResponse<AlbumSummaryDto>> => {
    const response = await api.get<ApiResponse<PaginatedResponse<AlbumSummaryDto>>>(
      '/v1/catalog/albums/new-releases',
      { params }
    );
    return response.data.data || emptyPage<AlbumSummaryDto>(params?.pageSize ?? 12);
  },

  listAlbums: async (params?: PaginatedRequest & {
    genreId?: number;
    artistId?: string;
    isPublished?: boolean;
    albumType?: number;
  }): Promise<PaginatedResponse<AlbumSummaryDto>> => {
    const response = await api.get<ApiResponse<PaginatedResponse<AlbumSummaryDto>>>(
      '/v1/catalog/albums',
      { params }
    );
    return response.data.data || emptyPage<AlbumSummaryDto>(params?.pageSize ?? 20);
  },

  createAlbum: async (data: CreateAlbumRequest): Promise<string> => {
    const response = await api.post<ApiResponse<string>>('/v1/catalog/albums', data);
    if (!response.data.data) throw new Error(response.data.message || 'Failed to create album');
    return response.data.data;
  },

  createSingle: async (data: CreateSingleRequest): Promise<CreateSingleResponse> => {
    const response = await api.post<ApiResponse<CreateSingleResponse>>('/v1/catalog/singles', data);
    if (!response.data.data) throw new Error(response.data.message || 'Failed to create single');
    return response.data.data;
  },

  editAlbum: async (albumId: string, data: EditAlbumRequest): Promise<string> => {
    const response = await api.put<ApiResponse<string>>(`/v1/catalog/albums/${albumId}`, data);
    if (!response.data.data) throw new Error(response.data.message || 'Failed to update album');
    return response.data.data;
  },

  publishAlbum: async (albumId: string): Promise<string> => {
    const response = await api.post<ApiResponse<string>>(`/v1/catalog/albums/${albumId}/publish`);
    if (!response.data.data) throw new Error(response.data.message || 'Failed to publish album');
    return response.data.data;
  },

  uploadAlbumCover: async (albumId: string, file: File): Promise<string> => {
    const formData = new FormData();
    formData.append('file', file);
    const response = await api.post<ApiResponse<{ fileId: string; url: string; sizeBytes: number }>>(
      `/v1/catalog/albums/${albumId}/cover`,
      formData,
      {
        headers: { 'Content-Type': 'multipart/form-data' },
      }
    );
    const url = response.data.data?.url;
    if (!url) throw new Error(response.data.message || 'Failed to upload album cover');
    return url;
  },

  createTrack: async (albumId: string, data: CreateTrackRequest): Promise<CreateTrackResponse> => {
    const response = await api.post<ApiResponse<CreateTrackResponse>>(
      `/v1/catalog/albums/${albumId}/tracks`,
      data
    );
    if (!response.data.data) throw new Error(response.data.message || 'Failed to create track');
    return response.data.data;
  },

  updateTrack: async (trackId: string, data: UpdateTrackRequest): Promise<string> => {
    const response = await api.put<ApiResponse<string>>(`/v1/catalog/tracks/${trackId}`, data);
    if (!response.data.data) throw new Error(response.data.message || 'Failed to update track');
    return response.data.data;
  },

  deleteTrack: async (trackId: string): Promise<string> => {
    const response = await api.delete<ApiResponse<string>>(`/v1/catalog/tracks/${trackId}`);
    if (!response.data.data) throw new Error(response.data.message || 'Failed to delete track');
    return response.data.data;
  },

  getTrackUploadUrl: async (
    trackId: string,
    data: GetTrackUploadUrlRequest
  ): Promise<TrackUploadUrlResponse> => {
    const response = await api.post<ApiResponse<TrackUploadUrlResponse>>(
      `/v1/catalog/tracks/${trackId}/audio/upload-url`,
      data
    );
    if (!response.data.data) throw new Error(response.data.message || 'Failed to get track upload URL');
    return response.data.data;
  },

  // Backwards-compatible alias
  initiateTrackUpload: async (
    trackId: string,
    data: GetTrackUploadUrlRequest
  ): Promise<TrackUploadUrlResponse> => {
    return catalogService.getTrackUploadUrl(trackId, data);
  },

  uploadToPresignedUrl: async (
    uploadUrl: string,
    file: File,
    onProgress?: (percent: number) => void,
    contentType?: string
  ): Promise<void> => {
    // Must match the content type the URL was signed with, or S3 rejects the signature
    await axios.put(uploadUrl, file, {
      headers: {
        'Content-Type': contentType || file.type || 'application/octet-stream',
      },
      onUploadProgress: (progressEvent) => {
        if (progressEvent.total && onProgress) {
          const percent = Math.round((progressEvent.loaded * 100) / progressEvent.total);
          onProgress(percent);
        }
      },
    });
  },

  getTrackStatus: async (trackId: string): Promise<TrackStatusResponse> => {
    const response = await api.get<ApiResponse<TrackStatusResponse>>(
      `/v1/catalog/tracks/${trackId}/status`
    );
    if (!response.data.data) throw new Error(response.data.message || 'Failed to fetch track status');
    return response.data.data;
  },

  batchCreateTracks: async (
    albumId: string,
    data: BatchCreateTracksRequest
  ): Promise<BatchCreateTracksResponse> => {
    const response = await api.post<ApiResponse<BatchCreateTracksResponse>>(
      `/v1/catalog/albums/${albumId}/tracks/batch`,
      data
    );
    if (!response.data.data) throw new Error(response.data.message || 'Failed to batch create tracks');
    return response.data.data;
  },
};

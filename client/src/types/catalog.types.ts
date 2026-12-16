export type AlbumType = 'Album' | 'EP' | 'Single';
export type FileStatus = 'PendingUpload' | 'PendingValidation' | 'Processing' | 'Available' | 'Failed';
export type PlaylistVisibility = 'Private' | 'Public' | 'Collaborative';

const ALBUM_TYPES: AlbumType[] = ['Album', 'EP', 'Single'];
const FILE_STATUSES: FileStatus[] = [
  'PendingUpload',
  'PendingValidation',
  'Processing',
  'Available',
  'Failed',
];
const PLAYLIST_VISIBILITIES: PlaylistVisibility[] = ['Private', 'Public', 'Collaborative'];

export function normalizeAlbumType(value: AlbumType | number | string | null | undefined): AlbumType {
  if (typeof value === 'number') {
    return ALBUM_TYPES[value] ?? 'Album';
  }
  if (typeof value === 'string') {
    const lower = value.toLowerCase();
    if (lower === 'ep' || lower === '1') return 'EP';
    if (lower === 'single' || lower === '2') return 'Single';
  }
  return 'Album';
}

export function toAlbumTypeValue(value: AlbumType): number {
  const index = ALBUM_TYPES.indexOf(value);
  return index >= 0 ? index : 0;
}

export function normalizeFileStatus(
  value: FileStatus | number | string | null | undefined
): FileStatus | null {
  if (value === null || value === undefined || value === '') return null;
  if (typeof value === 'number') {
    return FILE_STATUSES[value] ?? null;
  }
  if (typeof value === 'string') {
    const asNumber = Number(value);
    if (!Number.isNaN(asNumber) && value.trim() !== '') {
      return FILE_STATUSES[asNumber] ?? null;
    }
    const match = FILE_STATUSES.find((s) => s.toLowerCase() === value.toLowerCase());
    return match ?? null;
  }
  return null;
}

export function normalizePlaylistVisibility(
  value: PlaylistVisibility | number | string | null | undefined
): PlaylistVisibility {
  if (typeof value === 'number') {
    return PLAYLIST_VISIBILITIES[value] ?? 'Public';
  }
  if (typeof value === 'string') {
    const match = PLAYLIST_VISIBILITIES.find((v) => v.toLowerCase() === value.toLowerCase());
    if (match) return match;
    if (value === '0') return 'Private';
    if (value === '2') return 'Collaborative';
  }
  return 'Public';
}

export function toPlaylistVisibilityValue(value: PlaylistVisibility): number {
  const index = PLAYLIST_VISIBILITIES.indexOf(value);
  return index >= 0 ? index : 1;
}

export function formatDuration(totalSeconds: number): string {
  const safe = Math.max(0, Math.floor(totalSeconds || 0));
  const hours = Math.floor(safe / 3600);
  const mins = Math.floor((safe % 3600) / 60);
  const secs = safe % 60;
  if (hours > 0) {
    return `${hours}:${mins.toString().padStart(2, '0')}:${secs.toString().padStart(2, '0')}`;
  }
  return `${mins}:${secs.toString().padStart(2, '0')}`;
}

export interface GenreDto {
  id: number | string;
  name: string;
  type?: number | string;
  description?: string;
  colorHex?: string;
  imageUrl?: string;
}

export interface AlbumSummaryArtistDto {
  artistId: string;
  stageName: string;
  order: number;
}

export interface AlbumSummaryDto {
  id: string;
  title: string;
  albumType: AlbumType | number;
  releaseDate?: string | null;
  coverImageUrl?: string | null;
  trackCount: number;
  isPublished?: boolean;
  artists: AlbumSummaryArtistDto[];
}

export interface AlbumTrackArtistDto {
  artistId: string;
  stageName: string;
  order: number;
}

export interface AlbumGenreDto {
  id: number;
  name: string;
}

export interface AlbumTrackDto {
  id: string;
  title: string;
  durationSeconds: number;
  trackNumber: number;
  isExplicit: boolean;
  playCount: number;
  likeCount: number;
  fileStatus: FileStatus | number | null;
  artists: AlbumTrackArtistDto[];
}

export interface AlbumDetailsDto {
  id: string;
  title: string;
  albumType: AlbumType | number;
  isPublished: boolean;
  releaseDate?: string | null;
  coverImageUrl?: string | null;
  description?: string | null;
  trackCount: number;
  tracks: AlbumTrackDto[];
  genres: AlbumGenreDto[];
  artists: AlbumSummaryArtistDto[];
}

export interface ArtistTopTrackDto {
  id: string;
  title: string;
  durationSeconds: number;
  trackNumber: number;
  isExplicit: boolean;
  playCount: number;
  likeCount: number;
  albumId: string;
  albumTitle: string;
  albumCoverImageUrl?: string | null;
}

export interface ArtistAlbumDto {
  id: string;
  title: string;
  albumType: AlbumType | number;
  releaseDate?: string | null;
  coverImageUrl?: string | null;
  trackCount: number;
}

export interface ArtistProfileDto {
  id: string;
  userId: string;
  stageName: string;
  bio?: string | null;
  profilePicUrl?: string | null;
  coverImageUrl?: string | null;
  followerCount: number;
  monthlyListeners: number;
  totalStreams?: number;
  approvedAt?: string | null;
  isVerified?: boolean;
  topTracks: ArtistTopTrackDto[];
  albums: ArtistAlbumDto[];
}

export interface MyReleaseTrackDto {
  id: string;
  title: string;
  trackNumber: number;
  durationSeconds: number;
  isExplicit: boolean;
  fileStatus: FileStatus | number | null;
  failureReason?: string | null;
  processingStartedAt?: string | null;
}

export interface MyReleaseDto {
  id: string;
  title: string;
  albumType: AlbumType | number;
  isPublished: boolean;
  releaseDate?: string | null;
  coverImageUrl?: string | null;
  description?: string | null;
  trackCount: number;
  createdDate: string;
  tracks: MyReleaseTrackDto[];
}

export interface MyReleasesResponse {
  artistId: string;
  stageName: string;
  bio?: string | null;
  releases: MyReleaseDto[];
}

export interface CreateAlbumRequest {
  title: string;
  albumType: number;
  releaseDate?: string | null;
  coverImageUrl?: string | null;
  description?: string | null;
  genreIds?: number[];
  featuredArtistIds?: string[];
}

export interface EditAlbumRequest {
  title: string;
  albumType: number;
  releaseDate?: string | null;
  coverImageUrl?: string | null;
  description?: string | null;
  genreIds?: number[];
  featuredArtistIds?: string[];
}

export interface CreateSingleRequest {
  title: string;
  releaseDate?: string | null;
  coverImageUrl?: string | null;
  description?: string | null;
  genreIds?: number[];
  featuredArtistIds?: string[];
  isExplicit?: boolean;
}

export interface CreateSingleResponse {
  albumId: string;
  trackId: string;
}

export interface CreateTrackRequest {
  title: string;
  genreIds?: number[];
  featuredArtistIds?: string[];
  isExplicit?: boolean;
}

export interface CreateTrackResponse {
  trackId: string;
  trackNumber: number;
}

export interface UpdateTrackRequest {
  title: string;
  genreIds?: number[];
  featuredArtistIds?: string[];
  isExplicit?: boolean;
}

export interface UpdateArtistProfileRequest {
  stageName: string;
  bio?: string | null;
}

export interface TrackDto {
  id: string;
  title: string;
  artistId: string;
  artistName: string;
  albumId?: string;
  albumTitle?: string;
  coverImageUrl?: string;
  durationSeconds: number;
  playCount: number;
  isExplicit: boolean;
  audioUrl?: string;
  hlsPlaylistUrl?: string;
  orderNumber?: number;
}

export interface GetTrackUploadUrlRequest {
  fileName: string;
  fileSizeBytes: number;
  contentType?: string;
}

export interface TrackUploadUrlResponse {
  trackId: string;
  uploadUrl: string;
  expiresAt: string;
}

export type InitiateTrackUploadRequest = GetTrackUploadUrlRequest;
export type InitiateTrackUploadResponse = TrackUploadUrlResponse;

export interface TrackStatusResponse {
  trackId: string;
  /** null when no audio has been uploaded yet */
  status: FileStatus | number | null;
  failureReason?: string | null;
  processingStartedAt?: string | null;
  hlsPlaylistPath?: string | null;
  previewPlaylistPath?: string | null;
}

export interface BatchTrackItemRequest {
  title: string;
  fileName: string;
  fileSizeBytes: number;
  contentType?: string;
  genreIds?: number[];
  featuredArtistIds?: string[];
  isExplicit?: boolean;
}

export interface BatchCreateTracksRequest {
  tracks: BatchTrackItemRequest[];
}

export interface BatchTrackUploadItemResponse {
  trackId: string;
  trackNumber: number;
  title: string;
  uploadUrl: string;
  expiresAt: string;
}

export interface BatchCreateTracksResponse {
  albumId: string;
  tracks: BatchTrackUploadItemResponse[];
}

export interface LibraryItemDto {
  id: string;
  title: string;
  itemType: 'Playlist' | 'SystemPlaylist' | 'Album' | string;
  coverImageUrl?: string | null;
  trackCount: number;
  ownerId: string;
  addedAt: string;
  subtitle?: string | null;
}

export interface PlaylistTrackItemDto {
  id: string;
  trackId: string;
  position: number;
  createdDate: string;
  createdBy?: string | null;
}

export interface PlaylistDetailDto {
  id: string;
  title: string;
  description?: string | null;
  coverImageUrl?: string | null;
  ownerId: string;
  visibility: PlaylistVisibility | number;
  isSystem: boolean;
  trackCount: number;
  totalDurationSeconds: number;
  followerCount: number;
  isLikedByCurrentUser: boolean;
  isOwner: boolean;
  tracks: PlaylistTrackItemDto[];
}

export interface PublicPlaylistSummaryDto {
  id: string;
  title: string;
  description?: string | null;
  coverImageUrl?: string | null;
  ownerId: string;
  trackCount: number;
  followerCount: number;
  createdDate: string;
}

export interface CreatePlaylistRequest {
  title: string;
  description?: string | null;
  visibility?: number;
}

export interface EditPlaylistRequest {
  title: string;
  description?: string | null;
  visibility?: number;
}

export function albumTrackToPlayerTrack(
  track: AlbumTrackDto,
  album: Pick<AlbumDetailsDto, 'id' | 'title' | 'coverImageUrl' | 'artists'>
): TrackDto {
  const primaryArtist = track.artists[0] ?? album.artists[0];
  return {
    id: track.id,
    title: track.title,
    artistId: primaryArtist?.artistId ?? '',
    artistName:
      track.artists.map((a) => a.stageName).join(', ') ||
      album.artists.map((a) => a.stageName).join(', ') ||
      'Unknown Artist',
    albumId: album.id,
    albumTitle: album.title,
    coverImageUrl: album.coverImageUrl ?? undefined,
    durationSeconds: track.durationSeconds,
    playCount: track.playCount,
    isExplicit: track.isExplicit,
    orderNumber: track.trackNumber,
  };
}

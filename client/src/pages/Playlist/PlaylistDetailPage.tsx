import {
  AlertCircle,
  Camera,
  CheckCircle2,
  Clock,
  Heart,
  ListMusic,
  Loader2,
  Pencil,
  Trash2,
} from 'lucide-react';
import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { Button } from '../../components/common/Button';
import { Input } from '../../components/common/Input';
import { Skeleton } from '../../components/common/Skeleton';
import { useAuth } from '../../contexts/AuthContext';
import { playlistService } from '../../services/playlistService';
import {
  formatDuration,
  normalizePlaylistVisibility,
  PlaylistDetailDto,
  PlaylistVisibility,
  toPlaylistVisibilityValue,
} from '../../types/catalog.types';
import { cn } from '../../utils/cn';

const MAX_FILE_SIZE_BYTES = 5 * 1024 * 1024;
const ALLOWED_MIME_TYPES = ['image/jpeg', 'image/png', 'image/webp'];

export const PlaylistDetailPage: React.FC = () => {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const { isAuthenticated } = useAuth();

  const [playlist, setPlaylist] = useState<PlaylistDetailDto | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [isUploadingCover, setIsUploadingCover] = useState(false);
  const [isTogglingLike, setIsTogglingLike] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);

  // Edit playlist state
  const [isEditing, setIsEditing] = useState(false);
  const [editTitle, setEditTitle] = useState('');
  const [editDescription, setEditDescription] = useState('');
  const [editVisibility, setEditVisibility] = useState<PlaylistVisibility>('Public');
  const [isSavingEdit, setIsSavingEdit] = useState(false);

  const coverInputRef = useRef<HTMLInputElement>(null);

  const loadPlaylist = useCallback(async () => {
    if (!id) return;
    try {
      setIsLoading(true);
      setErrorMsg(null);
      const data =
        id === 'liked-songs'
          ? await playlistService.getLikedSongsPlaylist()
          : await playlistService.getPlaylist(id);
      setPlaylist(data);
      setEditTitle(data.title);
      setEditDescription(data.description ?? '');
      setEditVisibility(normalizePlaylistVisibility(data.visibility));
    } catch (err: any) {
      setErrorMsg(err?.response?.data?.message || err?.message || 'Playlist not found.');
    } finally {
      setIsLoading(false);
    }
  }, [id]);

  useEffect(() => {
    loadPlaylist();
  }, [loadPlaylist]);

  const handleCoverUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file || !playlist) return;

    if (!ALLOWED_MIME_TYPES.includes(file.type)) {
      setErrorMsg('Invalid image type. Only JPG, PNG, and WEBP are allowed.');
      return;
    }
    if (file.size > MAX_FILE_SIZE_BYTES) {
      setErrorMsg('Image exceeds maximum 5 MB limit.');
      return;
    }

    try {
      setIsUploadingCover(true);
      setErrorMsg(null);
      setSuccessMsg(null);
      const url = await playlistService.uploadPlaylistCover(playlist.id, file);
      setPlaylist((prev) => (prev ? { ...prev, coverImageUrl: url } : prev));
      setSuccessMsg('Playlist cover updated.');
    } catch (err: any) {
      setErrorMsg(err?.response?.data?.message || err?.message || 'Failed to upload playlist cover.');
    } finally {
      setIsUploadingCover(false);
    }
  };

  const handleToggleLike = async () => {
    if (!playlist || !isAuthenticated || playlist.isOwner) return;
    try {
      setIsTogglingLike(true);
      if (playlist.isLikedByCurrentUser) {
        await playlistService.unlikePlaylist(playlist.id);
        setPlaylist((prev) =>
          prev
            ? {
                ...prev,
                isLikedByCurrentUser: false,
                followerCount: Math.max(0, prev.followerCount - 1),
              }
            : prev
        );
      } else {
        await playlistService.likePlaylist(playlist.id);
        setPlaylist((prev) =>
          prev
            ? {
                ...prev,
                isLikedByCurrentUser: true,
                followerCount: prev.followerCount + 1,
              }
            : prev
        );
      }
    } catch (err: any) {
      setErrorMsg(err?.response?.data?.message || err?.message || 'Failed to update playlist like.');
    } finally {
      setIsTogglingLike(false);
    }
  };

  const handleSaveEdit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!playlist || !editTitle.trim()) return;

    try {
      setIsSavingEdit(true);
      setErrorMsg(null);
      await playlistService.editPlaylist(playlist.id, {
        title: editTitle.trim(),
        description: editDescription.trim() || null,
        visibility: toPlaylistVisibilityValue(editVisibility),
      });
      setIsEditing(false);
      setSuccessMsg('Playlist updated.');
      await loadPlaylist();
    } catch (err: any) {
      setErrorMsg(err?.response?.data?.message || err?.message || 'Failed to update playlist.');
    } finally {
      setIsSavingEdit(false);
    }
  };

  const handleDeletePlaylist = async () => {
    if (!playlist || playlist.isSystem) return;
    if (!window.confirm(`Delete playlist "${playlist.title}"?`)) return;

    try {
      await playlistService.deletePlaylist(playlist.id);
      navigate('/library');
    } catch (err: any) {
      setErrorMsg(err?.response?.data?.message || err?.message || 'Failed to delete playlist.');
    }
  };

  const handleRemoveTrack = async (trackId: string) => {
    if (!playlist) return;
    try {
      await playlistService.removeTrackFromPlaylist(playlist.id, trackId);
      setSuccessMsg('Track removed from playlist.');
      await loadPlaylist();
    } catch (err: any) {
      setErrorMsg(err?.response?.data?.message || err?.message || 'Failed to remove track.');
    }
  };

  if (isLoading) {
    return (
      <div className="space-y-6 p-2">
        <Skeleton className="h-60 w-full rounded-xl" />
        <Skeleton className="h-56 w-full rounded-xl" />
      </div>
    );
  }

  if (!playlist) {
    return (
      <div className="p-6 rounded-xl bg-white/5 border border-white/10 space-y-3">
        <div className="flex items-center gap-2 text-red-300 text-sm">
          <AlertCircle className="w-4 h-4" />
          <span>{errorMsg || 'Playlist not found.'}</span>
        </div>
        <Link to="/library" className="text-xs font-bold text-spotify-green hover:underline inline-block">
          ← Back to Library
        </Link>
      </div>
    );
  }

  const canEdit = playlist.isOwner && !playlist.isSystem;
  const visibilityLabel = normalizePlaylistVisibility(playlist.visibility);

  return (
    <div className="space-y-8 animate-in fade-in duration-300 pb-10">
      <input
        ref={coverInputRef}
        type="file"
        accept=".jpg,.jpeg,.png,.webp,image/jpeg,image/png,image/webp"
        className="hidden"
        onChange={handleCoverUpload}
      />

      {/* Playlist Header */}
      <div
        className={cn(
          'rounded-xl p-6 sm:p-8 flex flex-col sm:flex-row items-center sm:items-end gap-6 border border-white/10',
          playlist.isSystem
            ? 'bg-gradient-to-b from-indigo-700/70 to-[#121212]'
            : 'bg-gradient-to-b from-emerald-800/45 to-[#121212]'
        )}
      >
        <div
          onClick={() => canEdit && coverInputRef.current?.click()}
          className={cn(
            'relative w-48 h-48 rounded-lg overflow-hidden bg-white/10 shadow-2xl shrink-0 group',
            canEdit && 'cursor-pointer'
          )}
        >
          {playlist.isSystem ? (
            <div className="w-full h-full bg-gradient-to-br from-indigo-600 to-emerald-400 flex items-center justify-center">
              <Heart className="w-20 h-20 fill-white text-white" />
            </div>
          ) : playlist.coverImageUrl ? (
            <img
              src={playlist.coverImageUrl}
              alt={playlist.title}
              className="w-full h-full object-cover"
            />
          ) : (
            <div className="w-full h-full flex items-center justify-center text-spotify-muted">
              <ListMusic className="w-16 h-16" />
            </div>
          )}

          {canEdit && (
            <div className="absolute inset-0 bg-black/60 opacity-0 group-hover:opacity-100 transition-opacity flex flex-col items-center justify-center gap-1.5 text-white text-xs font-bold">
              {isUploadingCover ? (
                <Loader2 className="w-7 h-7 animate-spin" />
              ) : (
                <>
                  <Camera className="w-7 h-7" />
                  <span>Change Cover</span>
                </>
              )}
            </div>
          )}
        </div>

        <div className="space-y-3 text-center sm:text-left flex-1 min-w-0">
          <div className="flex items-center justify-center sm:justify-start gap-2">
            <span className="text-xs font-bold uppercase tracking-wider text-white/80">
              {playlist.isSystem ? 'System Playlist' : `${visibilityLabel} Playlist`}
            </span>
          </div>

          <h1 className="text-4xl sm:text-5xl font-black text-white tracking-tight break-words">
            {playlist.title}
          </h1>

          {playlist.description && (
            <p className="text-sm text-spotify-muted max-w-2xl">{playlist.description}</p>
          )}

          <div className="flex flex-wrap items-center justify-center sm:justify-start gap-2 text-xs text-white/80 font-medium">
            <span>{playlist.trackCount} {playlist.trackCount === 1 ? 'song' : 'songs'}</span>
            <span className="text-spotify-muted">•</span>
            <span>{formatDuration(playlist.totalDurationSeconds)}</span>
            {!playlist.isSystem && (
              <>
                <span className="text-spotify-muted">•</span>
                <span>{playlist.followerCount} likes</span>
              </>
            )}
          </div>
        </div>
      </div>

      {/* Feedback Alerts */}
      {errorMsg && (
        <div className="p-3.5 rounded-lg bg-red-500/15 border border-red-500/30 text-red-200 text-sm flex items-center gap-2">
          <AlertCircle className="w-4 h-4 shrink-0 text-red-400" />
          <span>{errorMsg}</span>
        </div>
      )}
      {successMsg && (
        <div className="p-3.5 rounded-lg bg-emerald-500/15 border border-emerald-500/30 text-emerald-200 text-sm flex items-center gap-2">
          <CheckCircle2 className="w-4 h-4 shrink-0 text-emerald-400" />
          <span>{successMsg}</span>
        </div>
      )}

      {/* Action Controls */}
      <div className="flex flex-wrap items-center gap-3 px-1">
        {isAuthenticated && !playlist.isOwner && !playlist.isSystem && (
          <Button
            type="button"
            variant="dark"
            size="sm"
            isLoading={isTogglingLike}
            onClick={handleToggleLike}
          >
            <Heart
              className={cn(
                'w-4 h-4 mr-1.5',
                playlist.isLikedByCurrentUser ? 'fill-spotify-green text-spotify-green' : 'text-white'
              )}
            />
            {playlist.isLikedByCurrentUser ? 'Saved' : 'Save Playlist'}
          </Button>
        )}

        {canEdit && (
          <>
            <Button
              type="button"
              variant="dark"
              size="sm"
              onClick={() => setIsEditing((v) => !v)}
            >
              <Pencil className="w-4 h-4 mr-1.5" />
              {isEditing ? 'Cancel Edit' : 'Edit Playlist'}
            </Button>
            <Button
              type="button"
              variant="dark"
              size="sm"
              onClick={() => coverInputRef.current?.click()}
              isLoading={isUploadingCover}
            >
              <Camera className="w-4 h-4 mr-1.5" />
              Upload Cover
            </Button>
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="border-red-500/40 text-red-300 hover:bg-red-500/15 hover:text-red-200"
              onClick={handleDeletePlaylist}
            >
              <Trash2 className="w-4 h-4 mr-1.5" />
              Delete
            </Button>
          </>
        )}
      </div>

      {/* Inline Edit Form */}
      {isEditing && canEdit && (
        <form
          onSubmit={handleSaveEdit}
          className="rounded-xl bg-white/[0.04] border border-white/10 p-5 space-y-4 max-w-2xl"
        >
          <Input
            label="Title"
            value={editTitle}
            onChange={(e) => setEditTitle(e.target.value)}
            required
          />
          <div className="flex flex-col gap-1.5">
            <label className="text-sm font-semibold text-white">Description</label>
            <textarea
              rows={2}
              value={editDescription}
              onChange={(e) => setEditDescription(e.target.value)}
              className="w-full rounded-md bg-white/10 border border-white/10 px-3 py-2 text-sm text-white focus:outline-none focus:ring-2 focus:ring-spotify-green"
            />
          </div>
          <div className="flex flex-col gap-1.5">
            <label className="text-sm font-semibold text-white">Visibility</label>
            <select
              value={editVisibility}
              onChange={(e) => setEditVisibility(e.target.value as PlaylistVisibility)}
              className="w-full rounded-md bg-white/10 border border-white/10 px-3 py-2 text-sm text-white focus:outline-none focus:ring-2 focus:ring-spotify-green"
            >
              <option value="Public" className="bg-[#181818]">Public</option>
              <option value="Private" className="bg-[#181818]">Private</option>
              <option value="Collaborative" className="bg-[#181818]">Collaborative</option>
            </select>
          </div>
          <div className="flex justify-end">
            <Button type="submit" size="sm" isLoading={isSavingEdit}>
              Save Changes
            </Button>
          </div>
        </form>
      )}

      {/* Tracklist */}
      <div className="space-y-1">
        <div className="grid grid-cols-12 gap-4 px-4 py-2 text-xs font-semibold uppercase tracking-wider text-spotify-muted border-b border-white/10">
          <div className="col-span-1 text-center">#</div>
          <div className="col-span-6">Track ID</div>
          <div className="col-span-3 hidden sm:block">Added</div>
          <div className="col-span-5 sm:col-span-2 flex justify-end">
            <Clock className="w-4 h-4" />
          </div>
        </div>

        {playlist.tracks.length === 0 ? (
          <div className="p-8 text-center text-sm text-spotify-muted">
            This playlist does not have any tracks yet.
          </div>
        ) : (
          playlist.tracks.map((item) => (
            <div
              key={item.id}
              className="grid grid-cols-12 gap-4 px-4 py-2.5 rounded-md items-center hover:bg-white/10 transition-colors"
            >
              <div className="col-span-1 text-center text-xs text-spotify-muted">
                {item.position}
              </div>
              <div className="col-span-6 text-sm font-medium text-white truncate font-mono">
                {item.trackId}
              </div>
              <div className="col-span-3 text-xs text-spotify-muted hidden sm:block">
                {new Date(item.createdDate).toLocaleDateString()}
              </div>
              <div className="col-span-5 sm:col-span-2 flex justify-end">
                {playlist.isOwner && (
                  <button
                    type="button"
                    onClick={() => handleRemoveTrack(item.trackId)}
                    className="p-1.5 rounded-full text-spotify-muted hover:text-red-400 hover:bg-red-500/10"
                    title="Remove from playlist"
                  >
                    <Trash2 className="w-4 h-4" />
                  </button>
                )}
              </div>
            </div>
          ))
        )}
      </div>
    </div>
  );
};

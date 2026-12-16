import {
  AlertCircle,
  ArrowLeft,
  Camera,
  CheckCircle2,
  Clock,
  ExternalLink,
  Loader2,
  Music,
  Pencil,
  Plus,
  Rocket,
  Trash2,
  UploadCloud,
} from 'lucide-react';
import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { BatchTrackUploadModal } from '../../components/catalog/BatchTrackUploadModal';
import { Button } from '../../components/common/Button';
import { Input } from '../../components/common/Input';
import { Skeleton } from '../../components/common/Skeleton';
import { catalogService } from '../../services/catalogService';
import {
  AlbumDetailsDto,
  AlbumType,
  FileStatus,
  formatDuration,
  GenreDto,
  normalizeAlbumType,
  normalizeFileStatus,
  toAlbumTypeValue,
  TrackStatusResponse,
} from '../../types/catalog.types';
import { cn } from '../../utils/cn';

const AUDIO_CONTENT_TYPES: Record<string, string> = {
  '.mp3': 'audio/mpeg',
  '.flac': 'audio/flac',
  '.wav': 'audio/wav',
  '.aac': 'audio/aac',
  '.m4a': 'audio/mp4',
};

function getErrorMessage(err: any, fallback: string): string {
  return err?.response?.data?.message || err?.message || fallback;
}

function getAudioContentType(file: File): string {
  const extMatch = file.name.toLowerCase().match(/\.[^/.]+$/);
  const ext = extMatch ? extMatch[0] : '';
  return file.type.startsWith('audio/') ? file.type : AUDIO_CONTENT_TYPES[ext] || 'audio/mpeg';
}

export const ReleaseEditorPage: React.FC = () => {
  const { albumId } = useParams<{ albumId: string }>();

  const [album, setAlbum] = useState<AlbumDetailsDto | null>(null);
  const [genres, setGenres] = useState<GenreDto[]>([]);
  const [trackStatuses, setTrackStatuses] = useState<Record<string, TrackStatusResponse>>({});
  const [isLoading, setIsLoading] = useState(true);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);

  // Release form state
  const [title, setTitle] = useState('');
  const [albumType, setAlbumType] = useState<AlbumType>('Album');
  const [description, setDescription] = useState('');
  const [releaseDate, setReleaseDate] = useState('');
  const [selectedGenreIds, setSelectedGenreIds] = useState<number[]>([]);
  const [isSavingAlbum, setIsSavingAlbum] = useState(false);
  const [isUploadingCover, setIsUploadingCover] = useState(false);
  const [isPublishing, setIsPublishing] = useState(false);

  // Track creation / editing state
  const [isBatchModalOpen, setIsBatchModalOpen] = useState(false);
  const [newTrackTitle, setNewTrackTitle] = useState('');
  const [newTrackExplicit, setNewTrackExplicit] = useState(false);
  const [isAddingTrack, setIsAddingTrack] = useState(false);
  const [uploadingTrackId, setUploadingTrackId] = useState<string | null>(null);
  const [editingTrackId, setEditingTrackId] = useState<string | null>(null);
  const [editTrackTitle, setEditTrackTitle] = useState('');
  const [editTrackExplicit, setEditTrackExplicit] = useState(false);
  const [isSavingTrack, setIsSavingTrack] = useState(false);

  const coverInputRef = useRef<HTMLInputElement>(null);
  const audioInputRef = useRef<HTMLInputElement>(null);
  const pendingAudioTrackIdRef = useRef<string | null>(null);

  const loadRelease = useCallback(async () => {
    if (!albumId) return;
    try {
      setIsLoading(true);
      setErrorMsg(null);
      const [albumData, genresRes] = await Promise.all([
        catalogService.getAlbum(albumId),
        catalogService.getGenres({ pageSize: 50 }),
      ]);
      setAlbum(albumData);
      setTitle(albumData.title);
      setAlbumType(normalizeAlbumType(albumData.albumType));
      setDescription(albumData.description ?? '');
      setReleaseDate(albumData.releaseDate ? albumData.releaseDate.slice(0, 10) : '');
      setSelectedGenreIds(albumData.genres.map((g) => g.id));
      setGenres(genresRes.items);

      // Fetch rich per-track statuses (including failureReason)
      if (albumData.tracks.length > 0) {
        const statuses = await Promise.all(
          albumData.tracks.map(async (t) => {
            try {
              const s = await catalogService.getTrackStatus(t.id);
              return [t.id, s] as const;
            } catch {
              return null;
            }
          })
        );
        const map: Record<string, TrackStatusResponse> = {};
        statuses.forEach((entry) => {
          if (entry) map[entry[0]] = entry[1];
        });
        setTrackStatuses(map);
      }
    } catch (err: any) {
      setErrorMsg(getErrorMessage(err, 'Failed to load release details.'));
    } finally {
      setIsLoading(false);
    }
  }, [albumId]);

  useEffect(() => {
    loadRelease();
  }, [loadRelease]);

  // Poll tracks in PendingUpload / PendingValidation / Processing
  useEffect(() => {
    if (!album) return;
    const activeIds = album.tracks
      .filter((t) => {
        const status = normalizeFileStatus(trackStatuses[t.id]?.status ?? t.fileStatus);
        return status === 'PendingUpload' || status === 'PendingValidation' || status === 'Processing';
      })
      .map((t) => t.id);

    if (activeIds.length === 0) return;

    const timer = window.setInterval(async () => {
      try {
        const updates = await Promise.all(
          activeIds.map(async (id) => {
            const s = await catalogService.getTrackStatus(id);
            return [id, s] as const;
          })
        );
        setTrackStatuses((prev) => {
          const next = { ...prev };
          updates.forEach(([id, s]) => {
            next[id] = s;
          });
          return next;
        });
      } catch {
        // Keep existing state on transient poll error
      }
    }, 5000);

    return () => window.clearInterval(timer);
  }, [album, trackStatuses]);

  const handleCoverUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file || !albumId) return;

    try {
      setIsUploadingCover(true);
      setErrorMsg(null);
      const url = await catalogService.uploadAlbumCover(albumId, file);
      setAlbum((prev) => (prev ? { ...prev, coverImageUrl: url } : prev));
      setSuccessMsg('Cover art uploaded.');
    } catch (err: any) {
      setErrorMsg(getErrorMessage(err, 'Failed to upload album cover.'));
    } finally {
      setIsUploadingCover(false);
    }
  };

  const handleSaveMetadata = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!albumId || !title.trim()) return;

    try {
      setIsSavingAlbum(true);
      setErrorMsg(null);
      setSuccessMsg(null);
      await catalogService.editAlbum(albumId, {
        title: title.trim(),
        albumType: toAlbumTypeValue(albumType),
        description: description.trim() || null,
        releaseDate: releaseDate || null,
        coverImageUrl: album?.coverImageUrl ?? null,
        genreIds: selectedGenreIds,
      });
      setSuccessMsg('Release details saved.');
      await loadRelease();
    } catch (err: any) {
      setErrorMsg(getErrorMessage(err, 'Failed to update release metadata.'));
    } finally {
      setIsSavingAlbum(false);
    }
  };

  const handleAddTrack = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!albumId || !newTrackTitle.trim()) return;

    try {
      setIsAddingTrack(true);
      setErrorMsg(null);
      await catalogService.createTrack(albumId, {
        title: newTrackTitle.trim(),
        isExplicit: newTrackExplicit,
        genreIds: selectedGenreIds.length > 0 ? selectedGenreIds : undefined,
      });
      setNewTrackTitle('');
      setNewTrackExplicit(false);
      setSuccessMsg('Track added. Upload an audio file for it below.');
      await loadRelease();
    } catch (err: any) {
      setErrorMsg(getErrorMessage(err, 'Failed to create track.'));
    } finally {
      setIsAddingTrack(false);
    }
  };

  const triggerSingleAudioUpload = (trackId: string) => {
    pendingAudioTrackIdRef.current = trackId;
    audioInputRef.current?.click();
  };

  const handleSingleAudioSelected = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    const trackId = pendingAudioTrackIdRef.current;
    pendingAudioTrackIdRef.current = null;
    if (!file || !trackId) return;

    try {
      setUploadingTrackId(trackId);
      setErrorMsg(null);
      const contentType = getAudioContentType(file);
      const presigned = await catalogService.getTrackUploadUrl(trackId, {
        fileName: file.name,
        fileSizeBytes: file.size,
        contentType,
      });
      await catalogService.uploadToPresignedUrl(presigned.uploadUrl, file, undefined, contentType);
      const latest = await catalogService.getTrackStatus(trackId);
      setTrackStatuses((prev) => ({ ...prev, [trackId]: latest }));
      setSuccessMsg('Audio uploaded and queued for processing.');
    } catch (err: any) {
      setErrorMsg(getErrorMessage(err, 'Failed to upload track audio.'));
    } finally {
      setUploadingTrackId(null);
    }
  };

  const startEditTrack = (trackId: string, currentTitle: string, currentExplicit: boolean) => {
    setEditingTrackId(trackId);
    setEditTrackTitle(currentTitle);
    setEditTrackExplicit(currentExplicit);
  };

  const handleSaveTrackEdit = async (trackId: string) => {
    if (!editTrackTitle.trim()) return;
    try {
      setIsSavingTrack(true);
      setErrorMsg(null);
      await catalogService.updateTrack(trackId, {
        title: editTrackTitle.trim(),
        isExplicit: editTrackExplicit,
      });
      setEditingTrackId(null);
      setSuccessMsg('Track updated.');
      await loadRelease();
    } catch (err: any) {
      setErrorMsg(getErrorMessage(err, 'Failed to update track.'));
    } finally {
      setIsSavingTrack(false);
    }
  };

  const handleDeleteTrack = async (trackId: string, trackTitle: string) => {
    if (!window.confirm(`Delete track "${trackTitle}"?`)) return;
    try {
      setErrorMsg(null);
      await catalogService.deleteTrack(trackId);
      setSuccessMsg(`Deleted "${trackTitle}".`);
      await loadRelease();
    } catch (err: any) {
      setErrorMsg(getErrorMessage(err, 'Failed to delete track.'));
    }
  };

  const handlePublish = async () => {
    if (!albumId) return;
    try {
      setIsPublishing(true);
      setErrorMsg(null);
      await catalogService.publishAlbum(albumId);
      setSuccessMsg('Release published! It is now live in the catalog.');
      await loadRelease();
    } catch (err: any) {
      setErrorMsg(getErrorMessage(err, 'Failed to publish release.'));
    } finally {
      setIsPublishing(false);
    }
  };

  if (isLoading) {
    return (
      <div className="space-y-6 p-2">
        <Skeleton className="h-44 w-full rounded-xl" />
        <Skeleton className="h-64 w-full rounded-xl" />
      </div>
    );
  }

  if (!album) {
    return (
      <div className="p-6 rounded-xl bg-white/5 border border-white/10 space-y-3">
        <p className="text-red-300 text-sm">{errorMsg || 'Release not found.'}</p>
        <Link to="/studio" className="text-xs font-bold text-spotify-green hover:underline">
          ← Back to Artist Studio
        </Link>
      </div>
    );
  }

  const hasCover = Boolean(album.coverImageUrl);
  const hasTracks = album.tracks.length > 0;
  const allTracksAvailable =
    hasTracks &&
    album.tracks.every((t) => {
      const s = normalizeFileStatus(trackStatuses[t.id]?.status ?? t.fileStatus);
      return s === 'Available';
    });
  const canPublish = !album.isPublished && hasTracks && allTracksAvailable;

  return (
    <div className="space-y-6 animate-in fade-in duration-300 pb-12">
      <input
        ref={coverInputRef}
        type="file"
        accept=".jpg,.jpeg,.png,.webp,image/jpeg,image/png,image/webp"
        className="hidden"
        onChange={handleCoverUpload}
      />
      <input
        ref={audioInputRef}
        type="file"
        accept=".mp3,.flac,.wav,.aac,.m4a,audio/mpeg,audio/flac,audio/wav,audio/aac,audio/mp4"
        className="hidden"
        onChange={handleSingleAudioSelected}
      />

      {/* Top Breadcrumb */}
      <div className="flex items-center justify-between">
        <Link
          to="/studio"
          className="inline-flex items-center gap-2 text-xs font-bold text-spotify-muted hover:text-white"
        >
          <ArrowLeft className="w-4 h-4" />
          Back to Artist Studio
        </Link>

        {album.isPublished && (
          <Link
            to={`/album/${album.id}`}
            className="inline-flex items-center gap-1.5 text-xs font-bold text-spotify-green hover:underline"
          >
            <span>Open Public Release</span>
            <ExternalLink className="w-3.5 h-3.5" />
          </Link>
        )}
      </div>

      {/* Header + Cover Art + Publish Checklist */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
        <div className="lg:col-span-2 rounded-xl bg-white/[0.04] border border-white/10 p-6 flex flex-col sm:flex-row gap-6 items-start">
          <div
            onClick={() => coverInputRef.current?.click()}
            className="relative w-40 h-40 rounded-lg overflow-hidden bg-white/10 shrink-0 cursor-pointer group border border-white/10"
          >
            {album.coverImageUrl ? (
              <img
                src={album.coverImageUrl}
                alt={album.title}
                className="w-full h-full object-cover"
              />
            ) : (
              <div className="w-full h-full flex flex-col items-center justify-center text-spotify-muted gap-2">
                <Music className="w-10 h-10" />
                <span className="text-[11px] font-semibold">Upload Cover</span>
              </div>
            )}
            <div className="absolute inset-0 bg-black/60 opacity-0 group-hover:opacity-100 transition-opacity flex flex-col items-center justify-center gap-1 text-white text-xs font-bold">
              {isUploadingCover ? (
                <Loader2 className="w-6 h-6 animate-spin" />
              ) : (
                <>
                  <Camera className="w-6 h-6" />
                  <span>Change Cover</span>
                </>
              )}
            </div>
          </div>

          <div className="space-y-2 flex-1 min-w-0">
            <div className="flex items-center gap-2">
              <span className="px-2.5 py-0.5 rounded bg-white/10 text-[11px] font-bold uppercase text-white">
                {normalizeAlbumType(album.albumType)}
              </span>
              <span
                className={cn(
                  'px-2.5 py-0.5 rounded text-[11px] font-bold uppercase',
                  album.isPublished
                    ? 'bg-emerald-500/20 text-emerald-300'
                    : 'bg-amber-500/20 text-amber-300'
                )}
              >
                {album.isPublished ? 'Published' : 'Draft'}
              </span>
            </div>
            <h1 className="text-3xl font-black text-white truncate">{album.title}</h1>
            <p className="text-xs text-spotify-muted">
              {album.tracks.length} {album.tracks.length === 1 ? 'track' : 'tracks'}
              {album.releaseDate ? ` · Release: ${new Date(album.releaseDate).toLocaleDateString()}` : ''}
            </p>
            <div className="pt-2 flex flex-wrap gap-2">
              <Button
                type="button"
                variant="dark"
                size="sm"
                onClick={() => coverInputRef.current?.click()}
                isLoading={isUploadingCover}
              >
                <Camera className="w-4 h-4 mr-1.5" />
                {hasCover ? 'Replace Cover' : 'Upload Cover'}
              </Button>
            </div>
          </div>
        </div>

        {/* Publish Readiness Checklist */}
        <div className="rounded-xl bg-white/[0.04] border border-white/10 p-5 flex flex-col justify-between gap-4">
          <div className="space-y-3">
            <h2 className="text-sm font-bold uppercase tracking-wider text-white">
              Publish Checklist
            </h2>
            <ChecklistRow ok={hasCover} label="Cover artwork uploaded (recommended)" optional />
            <ChecklistRow ok={hasTracks} label="At least 1 track added" />
            <ChecklistRow ok={allTracksAvailable} label="All tracks have Available audio" />
          </div>

          {album.isPublished ? (
            <div className="p-3 rounded-lg bg-emerald-500/15 border border-emerald-500/30 text-emerald-200 text-xs font-semibold flex items-center gap-2">
              <CheckCircle2 className="w-4 h-4 shrink-0 text-emerald-400" />
              <span>Published and visible to listeners.</span>
            </div>
          ) : (
            <Button
              type="button"
              variant="primary"
              disabled={!canPublish}
              isLoading={isPublishing}
              onClick={handlePublish}
              className="w-full"
            >
              <Rocket className="w-4 h-4 mr-1.5" />
              Publish Release
            </Button>
          )}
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

      {/* Release Metadata Form */}
      <form
        onSubmit={handleSaveMetadata}
        className="rounded-xl bg-white/[0.03] border border-white/10 p-6 space-y-4"
      >
        <h2 className="text-lg font-bold text-white">Release Details</h2>

        <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
          <Input
            label="Title"
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            required
          />
          <div className="flex flex-col gap-1.5">
            <label className="text-sm font-semibold text-white">Format</label>
            <select
              value={albumType}
              onChange={(e) => setAlbumType(e.target.value as AlbumType)}
              className="w-full rounded-md bg-white/10 border border-white/10 px-3 py-2 text-sm text-white focus:outline-none focus:ring-2 focus:ring-spotify-green"
            >
              <option value="Album" className="bg-[#181818]">Album</option>
              <option value="EP" className="bg-[#181818]">EP</option>
              <option value="Single" className="bg-[#181818]">Single</option>
            </select>
          </div>
          <Input
            label="Release Date"
            type="date"
            value={releaseDate}
            onChange={(e) => setReleaseDate(e.target.value)}
          />
        </div>

        <div className="flex flex-col gap-1.5">
          <label className="text-sm font-semibold text-white">Description</label>
          <textarea
            rows={2}
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            className="w-full rounded-md bg-white/10 border border-white/10 px-3 py-2 text-sm text-white focus:outline-none focus:ring-2 focus:ring-spotify-green"
          />
        </div>

        {genres.length > 0 && (
          <div className="space-y-2">
            <label className="text-sm font-semibold text-white">Genres & Moods</label>
            <div className="flex flex-wrap gap-2">
              {genres.map((g) => {
                const gid = Number(g.id);
                const selected = selectedGenreIds.includes(gid);
                return (
                  <button
                    key={g.id}
                    type="button"
                    onClick={() =>
                      setSelectedGenreIds((prev) =>
                        prev.includes(gid) ? prev.filter((id) => id !== gid) : [...prev, gid]
                      )
                    }
                    className={cn(
                      'px-3 py-1 rounded-full text-xs font-semibold border transition-colors',
                      selected
                        ? 'bg-spotify-green text-black border-spotify-green'
                        : 'bg-white/5 text-spotify-muted border-white/10 hover:text-white'
                    )}
                  >
                    {g.name}
                  </button>
                );
              })}
            </div>
          </div>
        )}

        <div className="flex justify-end">
          <Button type="submit" size="sm" isLoading={isSavingAlbum}>
            Save Details
          </Button>
        </div>
      </form>

      {/* Tracks & Audio Upload Section */}
      <section className="rounded-xl bg-white/[0.03] border border-white/10 p-6 space-y-5">
        <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
          <div>
            <h2 className="text-lg font-bold text-white">Tracks & Audio Files</h2>
            <p className="text-xs text-spotify-muted">
              Add tracks or batch-drop audio files. Status polls automatically while audio is validating or processing.
            </p>
          </div>
          {!album.isPublished && (
            <Button
              type="button"
              variant="primary"
              size="sm"
              onClick={() => setIsBatchModalOpen(true)}
            >
              <UploadCloud className="w-4 h-4 mr-1.5" />
              Batch Upload Audio
            </Button>
          )}
        </div>

        {/* Single Track Quick-Add Form */}
        {!album.isPublished && (
          <form
            onSubmit={handleAddTrack}
            className="flex flex-col sm:flex-row items-stretch sm:items-center gap-3 p-3 rounded-lg bg-black/30 border border-white/10"
          >
            <input
              type="text"
              value={newTrackTitle}
              onChange={(e) => setNewTrackTitle(e.target.value)}
              placeholder="New track title..."
              className="flex-1 bg-white/10 border border-white/10 rounded-md px-3 py-2 text-sm text-white placeholder:text-spotify-muted focus:outline-none focus:ring-2 focus:ring-spotify-green"
            />
            <label className="inline-flex items-center gap-2 text-xs text-white px-2 cursor-pointer">
              <input
                type="checkbox"
                checked={newTrackExplicit}
                onChange={(e) => setNewTrackExplicit(e.target.checked)}
                className="rounded border-white/20 bg-black/40 text-spotify-green focus:ring-0"
              />
              <span>Explicit</span>
            </label>
            <Button type="submit" variant="dark" size="sm" isLoading={isAddingTrack}>
              <Plus className="w-4 h-4 mr-1" />
              Add Track
            </Button>
          </form>
        )}

        {album.tracks.length === 0 ? (
          <div className="p-8 text-center text-sm text-spotify-muted border border-dashed border-white/10 rounded-lg">
            No tracks yet. Add a track above or use Batch Upload Audio to create & upload multiple tracks at once.
          </div>
        ) : (
          <div className="space-y-2">
            {album.tracks.map((track) => {
              const statusInfo = trackStatuses[track.id];
              const effectiveStatus = normalizeFileStatus(statusInfo?.status ?? track.fileStatus);
              const isEditing = editingTrackId === track.id;

              return (
                <div
                  key={track.id}
                  className="p-3.5 rounded-lg bg-white/[0.03] border border-white/10 flex flex-col sm:flex-row sm:items-center justify-between gap-3"
                >
                  <div className="flex items-center gap-3 min-w-0 flex-1">
                    <span className="w-6 text-right font-mono text-xs text-spotify-muted shrink-0">
                      {track.trackNumber}
                    </span>

                    {isEditing ? (
                      <div className="flex flex-wrap items-center gap-2 flex-1">
                        <input
                          type="text"
                          value={editTrackTitle}
                          onChange={(e) => setEditTrackTitle(e.target.value)}
                          className="flex-1 min-w-[160px] bg-black/50 border border-white/20 rounded px-2.5 py-1 text-sm text-white focus:outline-none focus:border-spotify-green"
                        />
                        <label className="inline-flex items-center gap-1.5 text-xs text-white cursor-pointer">
                          <input
                            type="checkbox"
                            checked={editTrackExplicit}
                            onChange={(e) => setEditTrackExplicit(e.target.checked)}
                          />
                          <span>Explicit</span>
                        </label>
                        <Button
                          type="button"
                          size="sm"
                          isLoading={isSavingTrack}
                          onClick={() => handleSaveTrackEdit(track.id)}
                        >
                          Save
                        </Button>
                        <Button
                          type="button"
                          variant="ghost"
                          size="sm"
                          onClick={() => setEditingTrackId(null)}
                        >
                          Cancel
                        </Button>
                      </div>
                    ) : (
                      <div className="min-w-0 flex-1">
                        <div className="flex items-center gap-2">
                          <span className="font-semibold text-sm text-white truncate">
                            {track.title}
                          </span>
                          {track.isExplicit && (
                            <span className="px-1.5 py-0.5 rounded bg-white/20 text-[10px] font-bold text-white">
                              E
                            </span>
                          )}
                        </div>
                        <div className="flex items-center gap-2 text-xs text-spotify-muted">
                          <span className="inline-flex items-center gap-1">
                            <Clock className="w-3 h-3" />
                            {formatDuration(track.durationSeconds)}
                          </span>
                          {statusInfo?.failureReason && (
                            <span className="text-red-400 truncate">
                              · {statusInfo.failureReason}
                            </span>
                          )}
                        </div>
                      </div>
                    )}
                  </div>

                  <div className="flex items-center gap-2 shrink-0">
                    <AudioStatusBadge status={effectiveStatus} />

                    {!album.isPublished && (
                      <Button
                        type="button"
                        variant="dark"
                        size="sm"
                        isLoading={uploadingTrackId === track.id}
                        onClick={() => triggerSingleAudioUpload(track.id)}
                      >
                        <UploadCloud className="w-3.5 h-3.5 mr-1" />
                        {effectiveStatus ? 'Replace Audio' : 'Upload Audio'}
                      </Button>
                    )}

                    <button
                      type="button"
                      onClick={() => startEditTrack(track.id, track.title, track.isExplicit)}
                      title="Edit track metadata"
                      className="p-2 rounded-full text-spotify-muted hover:text-white hover:bg-white/10"
                    >
                      <Pencil className="w-4 h-4" />
                    </button>

                    {!album.isPublished && (
                      <button
                        type="button"
                        onClick={() => handleDeleteTrack(track.id, track.title)}
                        title="Delete track"
                        className="p-2 rounded-full text-spotify-muted hover:text-red-400 hover:bg-red-500/10"
                      >
                        <Trash2 className="w-4 h-4" />
                      </button>
                    )}
                  </div>
                </div>
              );
            })}
          </div>
        )}
      </section>

      <BatchTrackUploadModal
        isOpen={isBatchModalOpen}
        onClose={() => setIsBatchModalOpen(false)}
        albumId={album.id}
        albumTitle={album.title}
        onSuccess={loadRelease}
      />
    </div>
  );
};

const ChecklistRow: React.FC<{ ok: boolean; label: string; optional?: boolean }> = ({
  ok,
  label,
  optional,
}) => (
  <div className="flex items-center gap-2.5 text-xs">
    {ok ? (
      <CheckCircle2 className="w-4 h-4 text-emerald-400 shrink-0" />
    ) : (
      <AlertCircle className={cn('w-4 h-4 shrink-0', optional ? 'text-spotify-muted' : 'text-amber-400')} />
    )}
    <span className={ok ? 'text-white' : 'text-spotify-muted'}>{label}</span>
  </div>
);

const AudioStatusBadge: React.FC<{ status: FileStatus | null }> = ({ status }) => {
  if (!status) {
    return (
      <span className="px-2.5 py-1 rounded-full text-[11px] font-bold bg-white/10 text-spotify-muted">
        No audio
      </span>
    );
  }

  const styles: Record<FileStatus, string> = {
    PendingUpload: 'bg-white/10 text-white/80',
    PendingValidation: 'bg-blue-500/20 text-blue-300',
    Processing: 'bg-amber-500/20 text-amber-300',
    Available: 'bg-emerald-500/20 text-emerald-300',
    Failed: 'bg-red-500/20 text-red-300',
  };

  return (
    <span className={cn('px-2.5 py-1 rounded-full text-[11px] font-bold inline-flex items-center gap-1', styles[status])}>
      {(status === 'PendingValidation' || status === 'Processing') && (
        <Loader2 className="w-3 h-3 animate-spin" />
      )}
      {status}
    </span>
  );
};

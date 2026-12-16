import {
  AlertCircle,
  CheckCircle2,
  Disc,
  Edit3,
  ExternalLink,
  Music,
  Plus,
  Sparkles,
  X,
} from 'lucide-react';
import React, { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Button } from '../../components/common/Button';
import { Input } from '../../components/common/Input';
import { Skeleton } from '../../components/common/Skeleton';
import { catalogService } from '../../services/catalogService';
import {
  AlbumType,
  GenreDto,
  MyReleaseDto,
  MyReleasesResponse,
  normalizeAlbumType,
  normalizeFileStatus,
  toAlbumTypeValue,
} from '../../types/catalog.types';
import { cn } from '../../utils/cn';

function getErrorMessage(err: any, fallback: string): string {
  return err?.response?.data?.message || err?.message || fallback;
}

export const ArtistStudioPage: React.FC = () => {
  const navigate = useNavigate();

  const [studio, setStudio] = useState<MyReleasesResponse | null>(null);
  const [genres, setGenres] = useState<GenreDto[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);

  // Profile editor state
  const [isEditingProfile, setIsEditingProfile] = useState(false);
  const [stageName, setStageName] = useState('');
  const [bio, setBio] = useState('');
  const [isSavingProfile, setIsSavingProfile] = useState(false);

  // Create release modal state
  const [isCreateOpen, setIsCreateOpen] = useState(false);
  const [releaseMode, setReleaseMode] = useState<'album' | 'single'>('album');
  const [newTitle, setNewTitle] = useState('');
  const [newAlbumType, setNewAlbumType] = useState<AlbumType>('Album');
  const [newDescription, setNewDescription] = useState('');
  const [newReleaseDate, setNewReleaseDate] = useState('');
  const [newGenreIds, setNewGenreIds] = useState<number[]>([]);
  const [singleIsExplicit, setSingleIsExplicit] = useState(false);
  const [isCreating, setIsCreating] = useState(false);

  const loadStudio = async () => {
    try {
      setIsLoading(true);
      setErrorMsg(null);
      const [releasesRes, genresRes] = await Promise.all([
        catalogService.getMyReleases(),
        catalogService.getGenres({ pageSize: 50 }),
      ]);
      setStudio(releasesRes);
      setStageName(releasesRes.stageName);
      setBio(releasesRes.bio ?? '');
      setGenres(genresRes.items);
    } catch (err: any) {
      setErrorMsg(getErrorMessage(err, 'Failed to load Artist Studio.'));
    } finally {
      setIsLoading(false);
    }
  };

  useEffect(() => {
    loadStudio();
  }, []);

  const handleSaveProfile = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!stageName.trim()) {
      setErrorMsg('Stage name is required.');
      return;
    }

    try {
      setIsSavingProfile(true);
      setErrorMsg(null);
      setSuccessMsg(null);
      await catalogService.updateArtistProfile({
        stageName: stageName.trim(),
        bio: bio.trim() || null,
      });
      setStudio((prev) =>
        prev
          ? {
              ...prev,
              stageName: stageName.trim(),
              bio: bio.trim() || null,
            }
          : prev
      );
      setIsEditingProfile(false);
      setSuccessMsg('Artist profile updated.');
    } catch (err: any) {
      setErrorMsg(getErrorMessage(err, 'Failed to update artist profile.'));
    } finally {
      setIsSavingProfile(false);
    }
  };

  const toggleGenre = (id: number) => {
    setNewGenreIds((prev) =>
      prev.includes(id) ? prev.filter((g) => g !== id) : [...prev, id]
    );
  };

  const handleCreateRelease = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newTitle.trim()) {
      setErrorMsg('Release title is required.');
      return;
    }

    try {
      setIsCreating(true);
      setErrorMsg(null);

      let albumId: string;
      if (releaseMode === 'single') {
        const res = await catalogService.createSingle({
          title: newTitle.trim(),
          description: newDescription.trim() || null,
          releaseDate: newReleaseDate || null,
          genreIds: newGenreIds.length > 0 ? newGenreIds : undefined,
          isExplicit: singleIsExplicit,
        });
        albumId = res.albumId;
      } else {
        albumId = await catalogService.createAlbum({
          title: newTitle.trim(),
          albumType: toAlbumTypeValue(newAlbumType),
          description: newDescription.trim() || null,
          releaseDate: newReleaseDate || null,
          genreIds: newGenreIds.length > 0 ? newGenreIds : undefined,
        });
      }

      setIsCreateOpen(false);
      navigate(`/studio/releases/${albumId}`);
    } catch (err: any) {
      setErrorMsg(getErrorMessage(err, 'Failed to create release.'));
    } finally {
      setIsCreating(false);
    }
  };

  const drafts = studio?.releases.filter((r) => !r.isPublished) ?? [];
  const published = studio?.releases.filter((r) => r.isPublished) ?? [];

  if (isLoading) {
    return (
      <div className="space-y-6 p-2">
        <Skeleton className="h-36 w-full rounded-xl" />
        <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">
          {Array.from({ length: 3 }).map((_, idx) => (
            <Skeleton key={idx} className="h-44 rounded-xl" />
          ))}
        </div>
      </div>
    );
  }

  return (
    <div className="space-y-8 animate-in fade-in duration-300 pb-10">
      {/* Studio Header & Artist Profile Card */}
      <div className="rounded-xl bg-gradient-to-br from-emerald-900/50 via-[#181818] to-[#121212] border border-white/10 p-6 space-y-4">
        <div className="flex flex-col md:flex-row md:items-center justify-between gap-4">
          <div className="space-y-1">
            <div className="flex items-center gap-2 text-xs font-bold uppercase tracking-wider text-spotify-green">
              <Sparkles className="w-4 h-4" />
              <span>Artist Studio</span>
            </div>
            <h1 className="text-3xl font-black text-white tracking-tight">
              {studio?.stageName || 'Your Studio'}
            </h1>
            <p className="text-sm text-spotify-muted max-w-2xl">
              {studio?.bio || 'Add a short artist bio so listeners know your sound.'}
            </p>
          </div>

          <div className="flex flex-wrap items-center gap-3">
            {studio?.artistId && (
              <Link
                to={`/artist/${studio.artistId}`}
                className="inline-flex items-center gap-2 px-4 py-2 rounded-full bg-white/10 hover:bg-white/20 text-white text-xs font-bold transition-colors"
              >
                <span>Public Profile</span>
                <ExternalLink className="w-3.5 h-3.5" />
              </Link>
            )}
            <Button
              variant="dark"
              size="sm"
              onClick={() => setIsEditingProfile((v) => !v)}
            >
              <Edit3 className="w-4 h-4 mr-1.5" />
              {isEditingProfile ? 'Cancel Edit' : 'Edit Profile'}
            </Button>
            <Button
              variant="primary"
              size="sm"
              onClick={() => setIsCreateOpen(true)}
            >
              <Plus className="w-4 h-4 mr-1.5" />
              New Release
            </Button>
          </div>
        </div>

        {isEditingProfile && (
          <form
            onSubmit={handleSaveProfile}
            className="pt-4 border-t border-white/10 grid grid-cols-1 md:grid-cols-2 gap-4"
          >
            <Input
              label="Stage Name"
              value={stageName}
              onChange={(e) => setStageName(e.target.value)}
              maxLength={100}
              required
            />
            <div className="flex flex-col gap-1.5">
              <label className="text-sm font-semibold text-white">Bio</label>
              <textarea
                rows={2}
                value={bio}
                onChange={(e) => setBio(e.target.value)}
                maxLength={1000}
                placeholder="Tell listeners about your music..."
                className="w-full rounded-md bg-white/10 border border-white/10 px-3 py-2 text-sm text-white placeholder:text-spotify-muted focus:outline-none focus:ring-2 focus:ring-spotify-green"
              />
            </div>
            <div className="md:col-span-2 flex justify-end">
              <Button type="submit" size="sm" isLoading={isSavingProfile}>
                Save Artist Profile
              </Button>
            </div>
          </form>
        )}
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

      {/* Draft Releases */}
      <section className="space-y-4">
        <div className="flex items-center justify-between">
          <h2 className="text-xl font-bold text-white">
            Drafts ({drafts.length})
          </h2>
        </div>

        {drafts.length === 0 ? (
          <div className="rounded-xl border border-dashed border-white/15 bg-white/[0.02] p-8 text-center space-y-3">
            <Disc className="w-8 h-8 text-spotify-muted mx-auto" />
            <p className="text-sm text-spotify-muted">
              No draft releases yet. Start an Album, EP, or 1-step Single to upload tracks.
            </p>
            <Button size="sm" onClick={() => setIsCreateOpen(true)}>
              Create Your First Release
            </Button>
          </div>
        ) : (
          <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">
            {drafts.map((release) => (
              <ReleaseCard key={release.id} release={release} />
            ))}
          </div>
        )}
      </section>

      {/* Published Releases */}
      <section className="space-y-4">
        <h2 className="text-xl font-bold text-white">
          Published ({published.length})
        </h2>

        {published.length === 0 ? (
          <div className="rounded-xl border border-white/10 bg-white/[0.02] p-6 text-sm text-spotify-muted">
            Once all tracks in a draft finish audio processing, publish it to appear here and on your public artist page.
          </div>
        ) : (
          <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">
            {published.map((release) => (
              <ReleaseCard key={release.id} release={release} />
            ))}
          </div>
        )}
      </section>

      {/* Create Release Modal */}
      {isCreateOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/80 backdrop-blur-sm p-4">
          <div className="w-full max-w-lg rounded-xl bg-[#1a1a1a] border border-white/10 shadow-2xl overflow-hidden">
            <div className="flex items-center justify-between p-5 border-b border-white/10">
              <h2 className="text-lg font-bold text-white">Create New Release</h2>
              <button
                onClick={() => setIsCreateOpen(false)}
                className="p-1.5 rounded-full text-spotify-muted hover:text-white hover:bg-white/10"
              >
                <X className="w-5 h-5" />
              </button>
            </div>

            <form onSubmit={handleCreateRelease} className="p-5 space-y-4 max-h-[80vh] overflow-y-auto">
              {/* Mode Toggle */}
              <div className="grid grid-cols-2 gap-2 p-1 rounded-lg bg-black/40 border border-white/10">
                <button
                  type="button"
                  onClick={() => setReleaseMode('album')}
                  className={cn(
                    'py-2 rounded-md text-xs font-bold transition-colors',
                    releaseMode === 'album'
                      ? 'bg-spotify-green text-black'
                      : 'text-spotify-muted hover:text-white'
                  )}
                >
                  Album / EP
                </button>
                <button
                  type="button"
                  onClick={() => setReleaseMode('single')}
                  className={cn(
                    'py-2 rounded-md text-xs font-bold transition-colors',
                    releaseMode === 'single'
                      ? 'bg-spotify-green text-black'
                      : 'text-spotify-muted hover:text-white'
                  )}
                >
                  1-Step Single
                </button>
              </div>

              <Input
                label="Title"
                value={newTitle}
                onChange={(e) => setNewTitle(e.target.value)}
                placeholder={releaseMode === 'single' ? 'Single & track title' : 'Album or EP title'}
                required
              />

              {releaseMode === 'album' ? (
                <div className="flex flex-col gap-1.5">
                  <label className="text-sm font-semibold text-white">Release Format</label>
                  <div className="flex gap-2">
                    {(['Album', 'EP'] as AlbumType[]).map((fmt) => (
                      <button
                        key={fmt}
                        type="button"
                        onClick={() => setNewAlbumType(fmt)}
                        className={cn(
                          'px-4 py-2 rounded-lg text-xs font-bold border transition-colors',
                          newAlbumType === fmt
                            ? 'bg-white text-black border-white'
                            : 'bg-white/5 text-white border-white/10 hover:bg-white/10'
                        )}
                      >
                        {fmt}
                      </button>
                    ))}
                  </div>
                </div>
              ) : (
                <label className="inline-flex items-center gap-2 text-xs text-white cursor-pointer">
                  <input
                    type="checkbox"
                    checked={singleIsExplicit}
                    onChange={(e) => setSingleIsExplicit(e.target.checked)}
                    className="rounded border-white/20 bg-black/40 text-spotify-green focus:ring-0"
                  />
                  <span>Mark track as Explicit (E)</span>
                </label>
              )}

              <Input
                label="Target Release Date (optional)"
                type="date"
                value={newReleaseDate}
                onChange={(e) => setNewReleaseDate(e.target.value)}
              />

              <div className="flex flex-col gap-1.5">
                <label className="text-sm font-semibold text-white">Description (optional)</label>
                <textarea
                  rows={2}
                  value={newDescription}
                  onChange={(e) => setNewDescription(e.target.value)}
                  placeholder="Story behind the release..."
                  className="w-full rounded-md bg-white/10 border border-white/10 px-3 py-2 text-sm text-white placeholder:text-spotify-muted focus:outline-none focus:ring-2 focus:ring-spotify-green"
                />
              </div>

              {genres.length > 0 && (
                <div className="space-y-2">
                  <label className="text-sm font-semibold text-white">Genres & Moods</label>
                  <div className="flex flex-wrap gap-2 max-h-32 overflow-y-auto p-1">
                    {genres.map((g) => {
                      const gid = Number(g.id);
                      const selected = newGenreIds.includes(gid);
                      return (
                        <button
                          key={g.id}
                          type="button"
                          onClick={() => toggleGenre(gid)}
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

              <div className="flex justify-end gap-3 pt-2">
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  onClick={() => setIsCreateOpen(false)}
                >
                  Cancel
                </Button>
                <Button type="submit" size="sm" isLoading={isCreating}>
                  {releaseMode === 'single' ? 'Create Single' : 'Create Draft'}
                </Button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
};

const ReleaseCard: React.FC<{ release: MyReleaseDto }> = ({ release }) => {
  const albumType = normalizeAlbumType(release.albumType);
  const readyCount = release.tracks.filter(
    (t) => normalizeFileStatus(t.fileStatus) === 'Available'
  ).length;
  const totalCount = release.tracks.length;

  return (
    <div className="rounded-xl bg-spotify-card hover:bg-spotify-card-hover border border-white/10 p-4 flex flex-col gap-4 transition-colors">
      <div className="flex items-start gap-4">
        {release.coverImageUrl ? (
          <img
            src={release.coverImageUrl}
            alt={release.title}
            className="w-20 h-20 rounded-lg object-cover shrink-0 shadow-md"
          />
        ) : (
          <div className="w-20 h-20 rounded-lg bg-white/10 flex items-center justify-center shrink-0 text-spotify-muted">
            <Music className="w-7 h-7" />
          </div>
        )}

        <div className="min-w-0 flex-1 space-y-1">
          <div className="flex items-center gap-2">
            <span className="px-2 py-0.5 rounded bg-white/10 text-[10px] font-bold uppercase text-white">
              {albumType}
            </span>
            <span
              className={cn(
                'px-2 py-0.5 rounded text-[10px] font-bold uppercase',
                release.isPublished
                  ? 'bg-emerald-500/20 text-emerald-300'
                  : 'bg-amber-500/20 text-amber-300'
              )}
            >
              {release.isPublished ? 'Published' : 'Draft'}
            </span>
          </div>
          <h3 className="font-bold text-white truncate">{release.title}</h3>
          <p className="text-xs text-spotify-muted">
            {totalCount} {totalCount === 1 ? 'track' : 'tracks'} · {readyCount}/{totalCount} audio ready
          </p>
        </div>
      </div>

      <div className="flex items-center justify-between pt-2 border-t border-white/10">
        <Link
          to={`/studio/releases/${release.id}`}
          className="text-xs font-bold text-spotify-green hover:underline"
        >
          Manage tracks & audio →
        </Link>
        {release.isPublished && (
          <Link
            to={`/album/${release.id}`}
            className="text-xs text-spotify-muted hover:text-white"
          >
            View public
          </Link>
        )}
      </div>
    </div>
  );
};

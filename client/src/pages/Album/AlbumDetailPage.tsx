import {
  AlertCircle,
  Clock,
  Heart,
  Music,
  Pause,
  Play,
} from 'lucide-react';
import React, { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { Button } from '../../components/common/Button';
import { Skeleton } from '../../components/common/Skeleton';
import { useAuth } from '../../contexts/AuthContext';
import { usePlayer } from '../../contexts/PlayerContext';
import { catalogService } from '../../services/catalogService';
import { playlistService } from '../../services/playlistService';
import {
  AlbumDetailsDto,
  albumTrackToPlayerTrack,
  formatDuration,
  normalizeAlbumType,
} from '../../types/catalog.types';
import { cn } from '../../utils/cn';

export const AlbumDetailPage: React.FC = () => {
  const { id } = useParams<{ id: string }>();
  const { isAuthenticated } = useAuth();
  const { currentTrack, isPlaying, playTrack, togglePlay } = usePlayer();

  const [album, setAlbum] = useState<AlbumDetailsDto | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [isSaved, setIsSaved] = useState(false);
  const [isTogglingSave, setIsTogglingSave] = useState(false);

  useEffect(() => {
    if (!id) return;
    let active = true;

    const load = async () => {
      try {
        setIsLoading(true);
        setErrorMsg(null);
        const data = await catalogService.getAlbum(id);
        if (active) setAlbum(data);
      } catch (err: any) {
        if (active) {
          setErrorMsg(err?.response?.data?.message || err?.message || 'Album not found.');
        }
      } finally {
        if (active) setIsLoading(false);
      }
    };

    load();
    return () => {
      active = false;
    };
  }, [id]);

  const handleToggleSaveAlbum = async () => {
    if (!album || !isAuthenticated) return;
    try {
      setIsTogglingSave(true);
      if (isSaved) {
        await playlistService.unlikeAlbum(album.id);
        setIsSaved(false);
      } else {
        await playlistService.likeAlbum(album.id);
        setIsSaved(true);
      }
    } catch {
      // Ignore transient toggle error
    } finally {
      setIsTogglingSave(false);
    }
  };

  if (isLoading) {
    return (
      <div className="space-y-6 p-2">
        <Skeleton className="h-60 w-full rounded-xl" />
        <Skeleton className="h-64 w-full rounded-xl" />
      </div>
    );
  }

  if (!album) {
    return (
      <div className="p-6 rounded-xl bg-white/5 border border-white/10 space-y-3">
        <div className="flex items-center gap-2 text-red-300 text-sm">
          <AlertCircle className="w-4 h-4" />
          <span>{errorMsg || 'Album could not be loaded.'}</span>
        </div>
        <Link to="/" className="text-xs font-bold text-spotify-green hover:underline inline-block">
          ← Back to Home
        </Link>
      </div>
    );
  }

  const playerTracks = album.tracks.map((t) => albumTrackToPlayerTrack(t, album));
  const totalSeconds = album.tracks.reduce((sum, t) => sum + (t.durationSeconds || 0), 0);
  const albumTypeLabel = normalizeAlbumType(album.albumType);

  return (
    <div className="space-y-8 animate-in fade-in duration-300 pb-10">
      {/* Header Banner */}
      <div className="rounded-xl bg-gradient-to-b from-emerald-900/45 to-[#121212] p-6 sm:p-8 flex flex-col sm:flex-row items-center sm:items-end gap-6 border border-white/10">
        <div className="w-48 h-48 rounded-lg overflow-hidden bg-white/10 shadow-2xl shrink-0">
          {album.coverImageUrl ? (
            <img src={album.coverImageUrl} alt={album.title} className="w-full h-full object-cover" />
          ) : (
            <div className="w-full h-full flex items-center justify-center text-spotify-muted">
              <Music className="w-16 h-16" />
            </div>
          )}
        </div>

        <div className="space-y-3 text-center sm:text-left min-w-0 flex-1">
          <span className="text-xs font-bold uppercase tracking-wider text-white/80">
            {albumTypeLabel}
          </span>
          <h1 className="text-4xl sm:text-5xl font-black text-white tracking-tight break-words">
            {album.title}
          </h1>

          {album.description && (
            <p className="text-sm text-spotify-muted max-w-2xl">{album.description}</p>
          )}

          <div className="flex flex-wrap items-center justify-center sm:justify-start gap-2 text-xs text-white/90 font-semibold">
            {album.artists.map((artist, idx) => (
              <React.Fragment key={artist.artistId}>
                {idx > 0 && <span className="text-spotify-muted">•</span>}
                <Link to={`/artist/${artist.artistId}`} className="hover:underline">
                  {artist.stageName}
                </Link>
              </React.Fragment>
            ))}
            {album.releaseDate && (
              <>
                <span className="text-spotify-muted">•</span>
                <span className="text-spotify-muted">
                  {new Date(album.releaseDate).getFullYear()}
                </span>
              </>
            )}
            <span className="text-spotify-muted">•</span>
            <span className="text-spotify-muted">
              {album.trackCount} {album.trackCount === 1 ? 'song' : 'songs'}, {formatDuration(totalSeconds)}
            </span>
          </div>

          {album.genres.length > 0 && (
            <div className="flex flex-wrap gap-2 justify-center sm:justify-start pt-1">
              {album.genres.map((g) => (
                <span
                  key={g.id}
                  className="px-2.5 py-0.5 rounded-full bg-white/10 text-[11px] font-semibold text-white/80"
                >
                  {g.name}
                </span>
              ))}
            </div>
          )}
        </div>
      </div>

      {/* Action Bar */}
      <div className="flex items-center gap-4 px-2">
        {playerTracks.length > 0 && (
          <button
            onClick={() => playTrack(playerTracks[0], playerTracks)}
            className="w-14 h-14 rounded-full bg-spotify-green text-black flex items-center justify-center hover:scale-105 transition-transform shadow-lg"
            title="Play release"
          >
            <Play className="w-7 h-7 fill-black ml-0.5" />
          </button>
        )}

        {isAuthenticated && (
          <Button
            type="button"
            variant="dark"
            size="sm"
            isLoading={isTogglingSave}
            onClick={handleToggleSaveAlbum}
          >
            <Heart
              className={cn(
                'w-4 h-4 mr-1.5',
                isSaved ? 'fill-spotify-green text-spotify-green' : 'text-white'
              )}
            />
            {isSaved ? 'Saved to Library' : 'Save Album'}
          </Button>
        )}
      </div>

      {/* Tracklist */}
      <div className="space-y-1">
        <div className="grid grid-cols-12 gap-4 px-4 py-2 text-xs font-semibold uppercase tracking-wider text-spotify-muted border-b border-white/10">
          <div className="col-span-1 text-center">#</div>
          <div className="col-span-7">Title</div>
          <div className="col-span-2 text-right hidden sm:block">Plays</div>
          <div className="col-span-4 sm:col-span-2 flex justify-end">
            <Clock className="w-4 h-4" />
          </div>
        </div>

        {album.tracks.length === 0 ? (
          <div className="p-8 text-center text-sm text-spotify-muted">
            No tracks have been added to this release yet.
          </div>
        ) : (
          album.tracks.map((track, idx) => {
            const pTrack = playerTracks[idx];
            const isCurrent = currentTrack?.id === track.id;

            return (
              <div
                key={track.id}
                onClick={() => (isCurrent ? togglePlay() : playTrack(pTrack, playerTracks))}
                className="grid grid-cols-12 gap-4 px-4 py-2.5 rounded-md items-center hover:bg-white/10 transition-colors cursor-pointer group"
              >
                <div className="col-span-1 text-center text-xs text-spotify-muted">
                  <span className="group-hover:hidden">
                    {isCurrent && isPlaying ? '▶' : track.trackNumber}
                  </span>
                  <span className="hidden group-hover:inline text-white">
                    {isCurrent && isPlaying ? (
                      <Pause className="w-4 h-4 inline fill-white" />
                    ) : (
                      <Play className="w-4 h-4 inline fill-white" />
                    )}
                  </span>
                </div>

                <div className="col-span-7 min-w-0">
                  <div className="flex items-center gap-2">
                    <span
                      className={cn(
                        'font-semibold text-sm truncate',
                        isCurrent ? 'text-spotify-green' : 'text-white'
                      )}
                    >
                      {track.title}
                    </span>
                    {track.isExplicit && (
                      <span className="px-1.5 py-0.2 rounded bg-white/20 text-[10px] font-bold text-white">
                        E
                      </span>
                    )}
                  </div>
                  <p className="text-xs text-spotify-muted truncate">
                    {track.artists.map((a) => a.stageName).join(', ')}
                  </p>
                </div>

                <div className="col-span-2 text-right text-xs text-spotify-muted hidden sm:block">
                  {track.playCount.toLocaleString()}
                </div>

                <div className="col-span-4 sm:col-span-2 text-right text-xs text-spotify-muted">
                  {formatDuration(track.durationSeconds)}
                </div>
              </div>
            );
          })
        )}
      </div>
    </div>
  );
};

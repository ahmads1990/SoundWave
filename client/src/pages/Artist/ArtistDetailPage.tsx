import {
  AlertCircle,
  BadgeCheck,
  Disc,
  Music,
  Pause,
  Play,
} from 'lucide-react';
import React, { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { Skeleton } from '../../components/common/Skeleton';
import { usePlayer } from '../../contexts/PlayerContext';
import { catalogService } from '../../services/catalogService';
import {
  ArtistProfileDto,
  formatDuration,
  normalizeAlbumType,
  TrackDto,
} from '../../types/catalog.types';
import { cn } from '../../utils/cn';

export const ArtistDetailPage: React.FC = () => {
  const { id } = useParams<{ id: string }>();
  const { currentTrack, isPlaying, playTrack, togglePlay } = usePlayer();

  const [artist, setArtist] = useState<ArtistProfileDto | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  useEffect(() => {
    if (!id) return;
    let active = true;

    const loadArtist = async () => {
      try {
        setIsLoading(true);
        setErrorMsg(null);
        const profile = await catalogService.getArtistProfile(id);
        if (active) setArtist(profile);
      } catch (err: any) {
        if (active) {
          setErrorMsg(err?.response?.data?.message || err?.message || 'Artist not found.');
        }
      } finally {
        if (active) setIsLoading(false);
      }
    };

    loadArtist();
    return () => {
      active = false;
    };
  }, [id]);

  if (isLoading) {
    return (
      <div className="space-y-6 p-2">
        <Skeleton className="h-64 w-full rounded-xl" />
        <Skeleton className="h-52 w-full rounded-xl" />
      </div>
    );
  }

  if (!artist) {
    return (
      <div className="p-6 rounded-xl bg-white/5 border border-white/10 space-y-3">
        <div className="flex items-center gap-2 text-red-300 text-sm">
          <AlertCircle className="w-4 h-4" />
          <span>{errorMsg || 'Artist profile not found.'}</span>
        </div>
        <Link to="/" className="text-xs font-bold text-spotify-green hover:underline inline-block">
          ← Back to Home
        </Link>
      </div>
    );
  }

  const playerTopTracks: TrackDto[] = artist.topTracks.map((t) => ({
    id: t.id,
    title: t.title,
    artistId: artist.id,
    artistName: artist.stageName,
    albumId: t.albumId,
    albumTitle: t.albumTitle,
    coverImageUrl: t.albumCoverImageUrl ?? undefined,
    durationSeconds: t.durationSeconds,
    playCount: t.playCount,
    isExplicit: t.isExplicit,
    orderNumber: t.trackNumber,
  }));

  return (
    <div className="space-y-8 animate-in fade-in duration-300 pb-10">
      {/* Artist Header Banner */}
      <div className="relative h-64 sm:h-72 rounded-xl overflow-hidden bg-gradient-to-b from-emerald-800/60 via-[#1b1b1b] to-[#121212] border border-white/10 flex flex-col justify-end p-6 sm:p-8">
        {artist.coverImageUrl && (
          <img
            src={artist.coverImageUrl}
            alt={artist.stageName}
            className="absolute inset-0 w-full h-full object-cover opacity-35"
          />
        )}
        <div className="relative z-10 space-y-2">
          <div className="flex items-center gap-1.5 text-xs font-bold text-sky-400">
            <BadgeCheck className="w-5 h-5 fill-sky-400 text-black" />
            <span>Verified Artist</span>
          </div>
          <h1 className="text-4xl sm:text-6xl font-black text-white tracking-tight">
            {artist.stageName}
          </h1>
          <div className="flex flex-wrap items-center gap-3 text-xs sm:text-sm text-white/80 font-medium pt-1">
            <span>{artist.monthlyListeners.toLocaleString()} monthly listeners</span>
            <span className="text-spotify-muted">•</span>
            <span>{artist.followerCount.toLocaleString()} followers</span>
            {typeof artist.totalStreams === 'number' && (
              <>
                <span className="text-spotify-muted">•</span>
                <span>{artist.totalStreams.toLocaleString()} total streams</span>
              </>
            )}
          </div>
          {artist.bio && (
            <p className="text-sm text-spotify-muted max-w-2xl pt-1">{artist.bio}</p>
          )}
        </div>
      </div>

      {/* Play Top Track */}
      {playerTopTracks.length > 0 && (
        <div className="flex items-center gap-4 px-2">
          <button
            onClick={() => playTrack(playerTopTracks[0], playerTopTracks)}
            className="w-14 h-14 rounded-full bg-spotify-green text-black flex items-center justify-center hover:scale-105 transition-transform shadow-lg"
            title="Play top tracks"
          >
            <Play className="w-7 h-7 fill-black ml-0.5" />
          </button>
        </div>
      )}

      {/* Popular Tracks */}
      <section className="space-y-4">
        <h2 className="text-2xl font-bold text-white">Popular</h2>

        {artist.topTracks.length === 0 ? (
          <div className="rounded-xl border border-white/10 bg-white/[0.02] p-6 text-sm text-spotify-muted">
            No published tracks yet.
          </div>
        ) : (
          <div className="space-y-1">
            {artist.topTracks.map((track, idx) => {
              const playerTrack = playerTopTracks[idx];
              const isCurrent = currentTrack?.id === track.id;

              return (
                <div
                  key={track.id}
                  onClick={() =>
                    isCurrent ? togglePlay() : playTrack(playerTrack, playerTopTracks)
                  }
                  className="grid grid-cols-12 gap-4 px-4 py-2.5 rounded-md items-center hover:bg-white/10 transition-colors cursor-pointer group"
                >
                  <div className="col-span-1 text-center text-xs text-spotify-muted">
                    <span className="group-hover:hidden">
                      {isCurrent && isPlaying ? '▶' : idx + 1}
                    </span>
                    <span className="hidden group-hover:inline text-white">
                      {isCurrent && isPlaying ? (
                        <Pause className="w-4 h-4 inline fill-white" />
                      ) : (
                        <Play className="w-4 h-4 inline fill-white" />
                      )}
                    </span>
                  </div>

                  <div className="col-span-7 flex items-center gap-3 min-w-0">
                    {track.albumCoverImageUrl ? (
                      <img
                        src={track.albumCoverImageUrl}
                        alt={track.albumTitle}
                        className="w-10 h-10 rounded object-cover shrink-0"
                      />
                    ) : (
                      <div className="w-10 h-10 rounded bg-white/10 flex items-center justify-center shrink-0 text-spotify-muted">
                        <Music className="w-4 h-4" />
                      </div>
                    )}

                    <div className="min-w-0">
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
                      <Link
                        to={`/album/${track.albumId}`}
                        onClick={(e) => e.stopPropagation()}
                        className="text-xs text-spotify-muted hover:underline truncate block"
                      >
                        {track.albumTitle}
                      </Link>
                    </div>
                  </div>

                  <div className="col-span-2 text-right text-xs text-spotify-muted hidden sm:block">
                    {track.playCount.toLocaleString()}
                  </div>

                  <div className="col-span-4 sm:col-span-2 text-right text-xs text-spotify-muted">
                    {formatDuration(track.durationSeconds)}
                  </div>
                </div>
              );
            })}
          </div>
        )}
      </section>

      {/* Discography */}
      <section className="space-y-4">
        <h2 className="text-2xl font-bold text-white">Discography</h2>

        {artist.albums.length === 0 ? (
          <div className="rounded-xl border border-white/10 bg-white/[0.02] p-6 text-sm text-spotify-muted">
            No published releases yet.
          </div>
        ) : (
          <div className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-5 gap-4">
            {artist.albums.map((album) => (
              <Link
                key={album.id}
                to={`/album/${album.id}`}
                className="bg-spotify-card hover:bg-spotify-card-hover p-4 rounded-lg transition-all duration-200 group flex flex-col gap-3"
              >
                <div className="aspect-square rounded-md overflow-hidden bg-white/10 shadow-md">
                  {album.coverImageUrl ? (
                    <img
                      src={album.coverImageUrl}
                      alt={album.title}
                      className="w-full h-full object-cover group-hover:scale-105 transition-transform duration-300"
                    />
                  ) : (
                    <div className="w-full h-full flex items-center justify-center text-spotify-muted">
                      <Disc className="w-10 h-10" />
                    </div>
                  )}
                </div>
                <div className="min-w-0">
                  <h3 className="font-bold text-sm text-white truncate">{album.title}</h3>
                  <p className="text-xs text-spotify-muted mt-0.5">
                    {album.releaseDate ? new Date(album.releaseDate).getFullYear() : 'Release'} ·{' '}
                    {normalizeAlbumType(album.albumType)}
                  </p>
                </div>
              </Link>
            ))}
          </div>
        )}
      </section>
    </div>
  );
};

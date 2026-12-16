import { Disc, ListMusic, Music } from 'lucide-react';
import React, { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Skeleton } from '../../components/common/Skeleton';
import { useAuth } from '../../contexts/AuthContext';
import { catalogService } from '../../services/catalogService';
import { playlistService } from '../../services/playlistService';
import {
  AlbumSummaryDto,
  normalizeAlbumType,
  PublicPlaylistSummaryDto,
} from '../../types/catalog.types';

export const HomePage: React.FC = () => {
  const { user } = useAuth();

  const [newReleases, setNewReleases] = useState<AlbumSummaryDto[]>([]);
  const [publicPlaylists, setPublicPlaylists] = useState<PublicPlaylistSummaryDto[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const getGreeting = () => {
    const hour = new Date().getHours();
    if (hour < 12) return 'Good morning';
    if (hour < 18) return 'Good afternoon';
    return 'Good evening';
  };

  useEffect(() => {
    let active = true;

    const loadHome = async () => {
      try {
        setIsLoading(true);
        setErrorMsg(null);
        const [releasesRes, playlistsRes] = await Promise.all([
          catalogService.getNewReleases({ pageIndex: 0, pageSize: 12 }),
          playlistService.getPublicPlaylists({ pageIndex: 0, pageSize: 10 }),
        ]);

        if (active) {
          setNewReleases(releasesRes.items);
          setPublicPlaylists(playlistsRes.items);
        }
      } catch (err: any) {
        if (active) {
          setErrorMsg(err?.response?.data?.message || err?.message || 'Unable to load catalog right now.');
        }
      } finally {
        if (active) setIsLoading(false);
      }
    };

    loadHome();
    return () => {
      active = false;
    };
  }, []);

  return (
    <div className="space-y-8 animate-in fade-in duration-300 pb-10">
      {/* Greeting Banner */}
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
        <div>
          <h1 className="text-3xl font-black text-white tracking-tight">
            {getGreeting()}
            {user?.userName ? `, ${user.userName}` : ''}
          </h1>
          <p className="text-sm text-spotify-muted mt-1">
            Explore fresh releases and community playlists across SoundWave.
          </p>
        </div>

        {user?.role === 'Artist' && (
          <Link
            to="/studio"
            className="inline-flex items-center justify-center px-4 py-2 rounded-full bg-spotify-green text-black font-bold text-xs hover:scale-105 transition-transform"
          >
            Open Artist Studio
          </Link>
        )}
      </div>

      {errorMsg && (
        <div className="p-4 rounded-lg bg-red-500/10 border border-red-500/20 text-sm text-red-200">
          {errorMsg}
        </div>
      )}

      {/* New Releases */}
      <section className="space-y-4">
        <div className="flex items-center justify-between">
          <h2 className="text-2xl font-bold text-white">New Releases</h2>
        </div>

        {isLoading ? (
          <div className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-6 gap-4">
            {Array.from({ length: 6 }).map((_, i) => (
              <Skeleton key={i} className="h-56 rounded-lg" />
            ))}
          </div>
        ) : newReleases.length === 0 ? (
          <div className="rounded-xl border border-dashed border-white/15 bg-white/[0.02] p-8 text-center space-y-2">
            <Disc className="w-8 h-8 text-spotify-muted mx-auto" />
            <p className="text-sm text-spotify-muted">
              No published releases yet. Published albums, EPs, and singles will appear here.
            </p>
          </div>
        ) : (
          <div className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-6 gap-4">
            {newReleases.map((album) => {
              const primaryArtist = album.artists[0];
              return (
                <Link
                  key={album.id}
                  to={`/album/${album.id}`}
                  className="bg-spotify-card hover:bg-spotify-card-hover p-3.5 rounded-lg transition-all duration-200 group flex flex-col gap-3"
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
                        <Music className="w-9 h-9" />
                      </div>
                    )}
                  </div>
                  <div className="min-w-0">
                    <h3 className="font-bold text-sm text-white truncate">{album.title}</h3>
                    <p className="text-xs text-spotify-muted truncate mt-0.5">
                      {primaryArtist ? primaryArtist.stageName : 'Unknown Artist'} ·{' '}
                      {normalizeAlbumType(album.albumType)}
                    </p>
                  </div>
                </Link>
              );
            })}
          </div>
        )}
      </section>

      {/* Public Playlists */}
      <section className="space-y-4">
        <div className="flex items-center justify-between">
          <h2 className="text-2xl font-bold text-white">Public Playlists</h2>
        </div>

        {isLoading ? (
          <div className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-5 gap-4">
            {Array.from({ length: 5 }).map((_, i) => (
              <Skeleton key={i} className="h-56 rounded-lg" />
            ))}
          </div>
        ) : publicPlaylists.length === 0 ? (
          <div className="rounded-xl border border-dashed border-white/15 bg-white/[0.02] p-8 text-center space-y-2">
            <ListMusic className="w-8 h-8 text-spotify-muted mx-auto" />
            <p className="text-sm text-spotify-muted">
              No public playlists available yet. Create a public playlist from your library to share it here.
            </p>
          </div>
        ) : (
          <div className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-5 gap-4">
            {publicPlaylists.map((pl) => (
              <Link
                key={pl.id}
                to={`/playlist/${pl.id}`}
                className="bg-spotify-card hover:bg-spotify-card-hover p-3.5 rounded-lg transition-all duration-200 group flex flex-col gap-3"
              >
                <div className="aspect-square rounded-md overflow-hidden bg-white/10 shadow-md">
                  {pl.coverImageUrl ? (
                    <img
                      src={pl.coverImageUrl}
                      alt={pl.title}
                      className="w-full h-full object-cover group-hover:scale-105 transition-transform duration-300"
                    />
                  ) : (
                    <div className="w-full h-full flex items-center justify-center text-spotify-muted">
                      <ListMusic className="w-9 h-9" />
                    </div>
                  )}
                </div>
                <div className="min-w-0">
                  <h3 className="font-bold text-sm text-white truncate">{pl.title}</h3>
                  <p className="text-xs text-spotify-muted truncate mt-0.5">
                    {pl.trackCount} {pl.trackCount === 1 ? 'song' : 'songs'} · {pl.followerCount} likes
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

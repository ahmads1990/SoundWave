import {
  Compass,
  Disc,
  Heart,
  Home,
  Library,
  ListMusic,
  Mic2,
  Plus,
  Radio,
  Search,
  Sparkles,
} from 'lucide-react';
import React, { useEffect, useState } from 'react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../../contexts/AuthContext';
import { playlistService } from '../../services/playlistService';
import { LibraryItemDto } from '../../types/catalog.types';
import { cn } from '../../utils/cn';

interface SidebarProps {
  className?: string;
}

export const Sidebar: React.FC<SidebarProps> = ({ className }) => {
  const location = useLocation();
  const navigate = useNavigate();
  const { user, isAuthenticated } = useAuth();
  const [filter, setFilter] = useState<'all' | 'playlists' | 'albums'>('all');
  const [libraryItems, setLibraryItems] = useState<LibraryItemDto[]>([]);

  useEffect(() => {
    if (!isAuthenticated) {
      setLibraryItems([]);
      return;
    }

    let active = true;
    playlistService
      .getLibrary()
      .then((items) => {
        if (active) setLibraryItems(items);
      })
      .catch(() => {
        if (active) setLibraryItems([]);
      });

    return () => {
      active = false;
    };
  }, [isAuthenticated, location.pathname]);

  const mainNav = [
    { name: 'Home', href: '/', icon: Home },
    { name: 'Search', href: '/search', icon: Search },
    { name: 'Discover', href: '/search', icon: Compass },
    ...(user?.role === 'Artist' ? [{ name: 'Artist Studio', href: '/studio', icon: Mic2 }] : []),
  ];

  const filteredItems = libraryItems.filter((item) => {
    if (filter === 'playlists') return item.itemType === 'Playlist' || item.itemType === 'SystemPlaylist';
    if (filter === 'albums') return item.itemType === 'Album';
    return true;
  });

  return (
    <aside
      className={cn(
        'flex flex-col gap-2 w-72 h-full bg-spotify-black p-2 text-spotify-muted select-none',
        className
      )}
    >
      {/* Top Navigation Block */}
      <div className="flex flex-col gap-1 rounded-lg bg-spotify-base p-3">
        <Link
          to="/"
          className="flex items-center gap-2.5 px-3 py-2 text-white font-extrabold text-lg tracking-tight"
        >
          <div className="flex items-center justify-center w-8 h-8 rounded-full bg-spotify-green text-black font-black">
            <Radio className="w-5 h-5 text-black fill-black" />
          </div>
          <span className="font-['Outfit'] tracking-wide text-xl">SoundWave</span>
        </Link>

        <nav className="mt-2 flex flex-col gap-1 font-semibold text-sm">
          {mainNav.map((item) => {
            const isActive =
              item.href === '/'
                ? location.pathname === '/'
                : location.pathname.startsWith(item.href);
            const Icon = item.icon;
            return (
              <Link
                key={item.name}
                to={item.href}
                className={cn(
                  'flex items-center gap-4 px-3 py-2.5 rounded-md transition-colors duration-200',
                  isActive
                    ? 'text-white bg-white/10 font-bold'
                    : 'text-spotify-muted hover:text-white'
                )}
              >
                <Icon className={cn('w-6 h-6', isActive ? 'text-spotify-green' : '')} />
                <span>{item.name}</span>
              </Link>
            );
          })}
        </nav>
      </div>

      {/* Your Library Block */}
      <div className="flex flex-col flex-1 rounded-lg bg-spotify-base p-2 overflow-hidden">
        <div className="flex items-center justify-between px-3 py-2">
          <Link
            to="/library"
            className="flex items-center gap-3 text-spotify-muted hover:text-white font-bold text-sm transition-colors"
          >
            <Library className="w-6 h-6" />
            <span>Your Library</span>
          </Link>
          <button
            type="button"
            onClick={() => navigate(isAuthenticated ? '/library?new=1' : '/login')}
            title="Create playlist"
            className="p-1.5 rounded-full text-spotify-muted hover:text-white hover:bg-white/10 transition-colors"
          >
            <Plus className="w-5 h-5" />
          </button>
        </div>

        {/* Filter Chips */}
        <div className="flex items-center gap-2 px-3 py-2 overflow-x-auto no-scrollbar">
          {(['all', 'playlists', 'albums'] as const).map((tag) => (
            <button
              key={tag}
              onClick={() => setFilter(tag)}
              className={cn(
                'px-3 py-1 rounded-full text-xs font-semibold capitalize transition-colors',
                filter === tag
                  ? 'bg-white text-black font-bold'
                  : 'bg-white/10 text-white hover:bg-white/20'
              )}
            >
              {tag}
            </button>
          ))}
        </div>

        {/* Library Items */}
        <div className="flex-1 overflow-y-auto px-1 py-1 space-y-1 mt-1">
          {!isAuthenticated ? (
            <div className="p-3 rounded-lg bg-white/5 text-xs space-y-2">
              <p className="text-white font-semibold">Sign in to build your library</p>
              <p className="text-spotify-muted">Save albums, like songs, and curate playlists.</p>
              <Link
                to="/login"
                className="inline-block px-3 py-1.5 rounded-full bg-white text-black font-bold hover:scale-105 transition-transform"
              >
                Log in
              </Link>
            </div>
          ) : filteredItems.length === 0 ? (
            <div className="p-3 text-xs text-spotify-muted">
              No items in your library yet.
            </div>
          ) : (
            filteredItems.map((item) => {
              const isSystem = item.itemType === 'SystemPlaylist';
              const href = isSystem
                ? '/playlist/liked-songs'
                : item.itemType === 'Album'
                ? `/album/${item.id}`
                : `/playlist/${item.id}`;

              return (
                <Link
                  key={`${item.itemType}-${item.id}`}
                  to={href}
                  className="flex items-center gap-3 p-2 rounded-md hover:bg-white/5 transition-colors group cursor-pointer"
                >
                  {isSystem ? (
                    <div className="flex items-center justify-center w-12 h-12 rounded bg-gradient-to-br from-indigo-600 to-emerald-400 text-white shadow-sm flex-shrink-0">
                      <Heart className="w-6 h-6 fill-white" />
                    </div>
                  ) : item.coverImageUrl ? (
                    <img
                      src={item.coverImageUrl}
                      alt={item.title}
                      className="w-12 h-12 rounded object-cover flex-shrink-0 shadow-sm"
                    />
                  ) : (
                    <div className="flex items-center justify-center w-12 h-12 rounded bg-white/10 text-spotify-muted flex-shrink-0">
                      {item.itemType === 'Album' ? (
                        <Disc className="w-5 h-5" />
                      ) : (
                        <ListMusic className="w-5 h-5" />
                      )}
                    </div>
                  )}

                  <div className="flex flex-col min-w-0 flex-1">
                    <span className="text-sm font-semibold text-white truncate group-hover:text-spotify-green transition-colors">
                      {item.title}
                    </span>
                    <span className="text-xs text-spotify-muted truncate">
                      {item.subtitle || `${item.itemType} • ${item.trackCount} songs`}
                    </span>
                  </div>
                </Link>
              );
            })
          )}
        </div>

        {/* Artist Banner Callout if Listener */}
        {user?.role === 'Listener' && (
          <div className="mt-auto p-3 rounded-lg bg-[#242424] border border-white/5 flex flex-col gap-2">
            <div className="flex items-center gap-2 text-xs font-bold text-spotify-green uppercase tracking-wide">
              <Sparkles className="w-4 h-4" />
              <span>Are you an Artist?</span>
            </div>
            <p className="text-xs text-spotify-muted leading-relaxed">
              Upload your tracks, manage releases, and check streaming analytics.
            </p>
            <Link
              to="/profile"
              className="mt-1 text-center py-1.5 px-3 rounded-full bg-white text-black font-bold text-xs hover:scale-105 transition-transform"
            >
              Apply for Artist Account
            </Link>
          </div>
        )}
      </div>
    </aside>
  );
};

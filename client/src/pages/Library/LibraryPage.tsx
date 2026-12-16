import {
  AlertCircle,
  Disc,
  Heart,
  ListMusic,
  Plus,
  X,
} from 'lucide-react';
import React, { useCallback, useEffect, useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { Button } from '../../components/common/Button';
import { Input } from '../../components/common/Input';
import { Skeleton } from '../../components/common/Skeleton';
import { playlistService } from '../../services/playlistService';
import {
  LibraryItemDto,
  PlaylistVisibility,
  toPlaylistVisibilityValue,
} from '../../types/catalog.types';
import { cn } from '../../utils/cn';

export const LibraryPage: React.FC = () => {
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();

  const [activeTab, setActiveTab] = useState<'all' | 'playlists' | 'albums'>('all');
  const [items, setItems] = useState<LibraryItemDto[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  // Create Playlist modal
  const [isCreateOpen, setIsCreateOpen] = useState(searchParams.get('new') === '1');
  const [newTitle, setNewTitle] = useState('');
  const [newDescription, setNewDescription] = useState('');
  const [newVisibility, setNewVisibility] = useState<PlaylistVisibility>('Public');
  const [isCreating, setIsCreating] = useState(false);

  const loadLibrary = useCallback(async () => {
    try {
      setIsLoading(true);
      setErrorMsg(null);
      const data = await playlistService.getLibrary();
      setItems(data);
    } catch (err: any) {
      setErrorMsg(err?.response?.data?.message || err?.message || 'Failed to load library.');
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    loadLibrary();
  }, [loadLibrary]);

  useEffect(() => {
    if (searchParams.get('new') === '1') {
      setIsCreateOpen(true);
    }
  }, [searchParams]);

  const closeModal = () => {
    setIsCreateOpen(false);
    if (searchParams.has('new')) {
      searchParams.delete('new');
      setSearchParams(searchParams, { replace: true });
    }
  };

  const handleCreatePlaylist = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newTitle.trim()) return;

    try {
      setIsCreating(true);
      setErrorMsg(null);
      const playlistId = await playlistService.createPlaylist({
        title: newTitle.trim(),
        description: newDescription.trim() || null,
        visibility: toPlaylistVisibilityValue(newVisibility),
      });
      setNewTitle('');
      setNewDescription('');
      closeModal();
      navigate(`/playlist/${playlistId}`);
    } catch (err: any) {
      setErrorMsg(err?.response?.data?.message || err?.message || 'Failed to create playlist.');
    } finally {
      setIsCreating(false);
    }
  };

  const systemLiked = items.find((i) => i.itemType === 'SystemPlaylist');
  const playlists = items.filter((i) => i.itemType === 'Playlist');
  const albums = items.filter((i) => i.itemType === 'Album');

  const visibleItems =
    activeTab === 'playlists'
      ? playlists
      : activeTab === 'albums'
      ? albums
      : [...playlists, ...albums];

  return (
    <div className="space-y-6 animate-in fade-in duration-300 pb-10">
      {/* Header & Tabs */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2">
          {(['all', 'playlists', 'albums'] as const).map((tab) => (
            <button
              key={tab}
              onClick={() => setActiveTab(tab)}
              className={cn(
                'px-4 py-2 rounded-full text-xs font-bold capitalize transition-colors',
                activeTab === tab
                  ? 'bg-white text-black font-extrabold'
                  : 'bg-white/10 text-white hover:bg-white/20'
              )}
            >
              {tab}
            </button>
          ))}
        </div>

        <Button
          type="button"
          variant="dark"
          size="sm"
          onClick={() => setIsCreateOpen(true)}
        >
          <Plus className="w-4 h-4 mr-1.5" />
          New Playlist
        </Button>
      </div>

      {errorMsg && (
        <div className="p-3.5 rounded-lg bg-red-500/15 border border-red-500/30 text-red-200 text-sm flex items-center gap-2">
          <AlertCircle className="w-4 h-4 shrink-0 text-red-400" />
          <span>{errorMsg}</span>
        </div>
      )}

      {isLoading ? (
        <div className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-5 gap-4">
          {Array.from({ length: 5 }).map((_, i) => (
            <Skeleton key={i} className="h-56 rounded-lg" />
          ))}
        </div>
      ) : (
        <div className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-5 gap-4">
          {(activeTab === 'all' || activeTab === 'playlists') && (
            <Link
              to="/playlist/liked-songs"
              className="col-span-2 bg-gradient-to-br from-indigo-700 via-indigo-900 to-emerald-800 p-5 rounded-lg flex flex-col justify-end relative group shadow-lg cursor-pointer min-h-[220px]"
            >
              <div className="flex flex-col gap-2">
                <Heart className="w-8 h-8 fill-white text-white" />
                <h3 className="text-2xl font-black text-white">Liked Songs</h3>
                <p className="text-xs text-white/80 font-medium">
                  {systemLiked ? `${systemLiked.trackCount} liked songs` : 'Your liked tracks'}
                </p>
              </div>
            </Link>
          )}

          {visibleItems.map((item) => {
            const href = item.itemType === 'Album' ? `/album/${item.id}` : `/playlist/${item.id}`;
            return (
              <Link
                key={`${item.itemType}-${item.id}`}
                to={href}
                className="bg-spotify-card hover:bg-spotify-card-hover p-4 rounded-lg transition-colors flex flex-col gap-3 group"
              >
                <div className="aspect-square rounded-md overflow-hidden bg-white/10 shadow-md">
                  {item.coverImageUrl ? (
                    <img
                      src={item.coverImageUrl}
                      alt={item.title}
                      className="w-full h-full object-cover group-hover:scale-105 transition-transform duration-300"
                    />
                  ) : (
                    <div className="w-full h-full flex items-center justify-center text-spotify-muted">
                      {item.itemType === 'Album' ? (
                        <Disc className="w-10 h-10" />
                      ) : (
                        <ListMusic className="w-10 h-10" />
                      )}
                    </div>
                  )}
                </div>
                <div className="min-w-0">
                  <h3 className="font-bold text-white text-sm truncate">{item.title}</h3>
                  <p className="text-xs text-spotify-muted truncate mt-0.5">
                    {item.subtitle || `${item.itemType} · ${item.trackCount} songs`}
                  </p>
                </div>
              </Link>
            );
          })}
        </div>
      )}

      {!isLoading && visibleItems.length === 0 && activeTab === 'albums' && (
        <div className="rounded-xl border border-dashed border-white/15 bg-white/[0.02] p-8 text-center text-sm text-spotify-muted">
          No saved albums yet. Save an album from its release page to see it here.
        </div>
      )}

      {/* New Playlist Modal */}
      {isCreateOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/80 backdrop-blur-sm p-4">
          <div className="w-full max-w-md rounded-xl bg-[#1a1a1a] border border-white/10 shadow-2xl overflow-hidden">
            <div className="flex items-center justify-between p-5 border-b border-white/10">
              <h2 className="text-lg font-bold text-white">Create Playlist</h2>
              <button
                onClick={closeModal}
                className="p-1.5 rounded-full text-spotify-muted hover:text-white hover:bg-white/10"
              >
                <X className="w-5 h-5" />
              </button>
            </div>

            <form onSubmit={handleCreatePlaylist} className="p-5 space-y-4">
              <Input
                label="Playlist Title"
                value={newTitle}
                onChange={(e) => setNewTitle(e.target.value)}
                placeholder="My Awesome Mix"
                required
              />

              <div className="flex flex-col gap-1.5">
                <label className="text-sm font-semibold text-white">Description</label>
                <textarea
                  rows={2}
                  value={newDescription}
                  onChange={(e) => setNewDescription(e.target.value)}
                  placeholder="Optional description..."
                  className="w-full rounded-md bg-white/10 border border-white/10 px-3 py-2 text-sm text-white placeholder:text-spotify-muted focus:outline-none focus:ring-2 focus:ring-spotify-green"
                />
              </div>

              <div className="flex flex-col gap-1.5">
                <label className="text-sm font-semibold text-white">Visibility</label>
                <select
                  value={newVisibility}
                  onChange={(e) => setNewVisibility(e.target.value as PlaylistVisibility)}
                  className="w-full rounded-md bg-white/10 border border-white/10 px-3 py-2 text-sm text-white focus:outline-none focus:ring-2 focus:ring-spotify-green"
                >
                  <option value="Public" className="bg-[#181818]">Public</option>
                  <option value="Private" className="bg-[#181818]">Private</option>
                  <option value="Collaborative" className="bg-[#181818]">Collaborative</option>
                </select>
              </div>

              <div className="flex justify-end gap-3 pt-2">
                <Button type="button" variant="ghost" size="sm" onClick={closeModal}>
                  Cancel
                </Button>
                <Button type="submit" size="sm" isLoading={isCreating}>
                  Create
                </Button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
};

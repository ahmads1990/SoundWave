import Hls, { ErrorData, Events } from 'hls.js';
import React, { createContext, useContext, useEffect, useRef, useState } from 'react';
import { resolvePlaylistUrl, streamingService } from '../services/streamingService';
import { TrackDto } from '../types/catalog.types';
import { PlaybackState, RepeatMode } from '../types/player.types';

interface PlayerContextType extends PlaybackState {
  playTrack: (track: TrackDto, queue?: TrackDto[]) => void;
  togglePlay: () => void;
  seek: (seconds: number) => void;
  setVolume: (volume: number) => void;
  toggleMute: () => void;
  toggleShuffle: () => void;
  toggleRepeat: () => void;
  nextTrack: () => void;
  prevTrack: () => void;
  toggleLikeTrack: (trackId: string) => void;
  isLiked: (trackId: string) => boolean;
  addToQueue: (track: TrackDto) => void;
}

const TRACK_UNAVAILABLE_ERROR = "This track isn't available";
const PLAYBACK_FAILED_ERROR = 'Unable to play this track. Please try again.';
const HLS_UNSUPPORTED_ERROR = 'HLS playback is not supported in this browser.';

const PlayerContext = createContext<PlayerContextType | undefined>(undefined);

function isHttpNotFound(err: unknown): boolean {
  return (
    typeof err === 'object' &&
    err !== null &&
    'response' in err &&
    typeof (err as { response?: { status?: unknown } }).response?.status === 'number' &&
    (err as { response: { status: number } }).response.status === 404
  );
}

function clearAudioSource(audio: HTMLAudioElement): void {
  try {
    audio.pause();
  } catch {
    // Ignore pause errors in non-media environments
  }
  audio.removeAttribute('src');
  if (typeof audio.load === 'function') {
    try {
      audio.load();
    } catch {
      // Ignore unimplemented load() in jsdom
    }
  }
}

export const PlayerProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const [currentTrack, setCurrentTrack] = useState<TrackDto | null>(null);
  const [isPlaying, setIsPlaying] = useState<boolean>(false);
  const [isBuffering, setIsBuffering] = useState<boolean>(false);
  const [volume, setVolumeState] = useState<number>(0.75);
  const [prevVolume, setPrevVolume] = useState<number>(0.75);
  const [isMuted, setIsMuted] = useState<boolean>(false);
  const [currentTime, setCurrentTime] = useState<number>(0);
  const [duration, setDuration] = useState<number>(0);
  const [repeatMode, setRepeatMode] = useState<RepeatMode>('off');
  const [isShuffle, setIsShuffle] = useState<boolean>(false);
  const [queue, setQueue] = useState<TrackDto[]>([]);
  const [queueIndex, setQueueIndex] = useState<number>(0);
  const [likedTrackIds, setLikedTrackIds] = useState<string[]>([]);
  const [isPreview, setIsPreview] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);

  const audioRef = useRef<HTMLAudioElement | null>(null);
  if (!audioRef.current) {
    const audio = new Audio();
    audio.preload = 'metadata';
    audioRef.current = audio;
  }

  const hlsRef = useRef<Hls | null>(null);
  const requestIdRef = useRef<number>(0);
  const shouldPlayRef = useRef<boolean>(false);
  const hasLoadedSourceRef = useRef<boolean>(false);
  const hasReloadedPlaylistRef = useRef<boolean>(false);
  const hasRestartedPlaybackRef = useRef<boolean>(false);
  const isAwaitingRecoveryRef = useRef<boolean>(false);
  const activePlaylistUrlRef = useRef<string | null>(null);
  const pendingSeekTimeRef = useRef<number | null>(null);

  const currentTrackRef = useRef<TrackDto | null>(null);
  const currentTimeRef = useRef<number>(0);
  const durationRef = useRef<number>(0);
  const queueRef = useRef<TrackDto[]>([]);
  const queueIndexRef = useRef<number>(0);
  const repeatModeRef = useRef<RepeatMode>('off');
  const isShuffleRef = useRef<boolean>(false);
  const isPreviewRef = useRef<boolean>(false);
  const nextTrackRef = useRef<() => void>(() => {});

  const destroyHls = () => {
    if (hlsRef.current) {
      hlsRef.current.destroy();
      hlsRef.current = null;
    }
  };

  const failPlayback = (message: string) => {
    const audio = audioRef.current!;
    destroyHls();
    clearAudioSource(audio);
    shouldPlayRef.current = false;
    hasLoadedSourceRef.current = false;
    activePlaylistUrlRef.current = null;
    pendingSeekTimeRef.current = null;
    setIsPlaying(false);
    setIsBuffering(false);
    setError(message);
  };

  const playAudioSafely = async (audio: HTMLAudioElement, requestId: number) => {
    try {
      await audio.play();
    } catch (err) {
      if (requestIdRef.current !== requestId) {
        return;
      }
      setIsBuffering(false);
      setIsPlaying(false);
      if (err instanceof DOMException && err.name === 'NotAllowedError') {
        setError('Press play to start listening.');
      }
    }
  };

  const restartPlayback = async (track: TrackDto, requestId: number, resumeTime: number) => {
    try {
      const playback = await streamingService.startPlayback(track.id);
      if (requestIdRef.current !== requestId) {
        return;
      }

      setIsPreview(playback.isPreview);
      isPreviewRef.current = playback.isPreview;

      const resolvedUrl = resolvePlaylistUrl(playback.playlistUrl);
      activePlaylistUrlRef.current = resolvedUrl;
      attachStream(track, resolvedUrl, requestId, resumeTime);
    } catch (err) {
      if (requestIdRef.current !== requestId) {
        return;
      }

      if (isHttpNotFound(err)) {
        failPlayback(TRACK_UNAVAILABLE_ERROR);
      } else {
        failPlayback(PLAYBACK_FAILED_ERROR);
      }
    }
  };

  const attachStream = (
    track: TrackDto,
    resolvedPlaylistUrl: string,
    requestId: number,
    resumeTime: number
  ) => {
    const audio = audioRef.current!;
    destroyHls();

    pendingSeekTimeRef.current = resumeTime > 0 ? resumeTime : null;
    hasLoadedSourceRef.current = true;

    if (Hls.isSupported()) {
      const hls = new Hls({
        xhrSetup: (xhr) => {
          xhr.withCredentials = false;
        },
      });
      hlsRef.current = hls;

      const handleManifestParsed = () => {
        if (requestIdRef.current !== requestId || hlsRef.current !== hls) {
          return;
        }

        const targetSeek = pendingSeekTimeRef.current;
        if (targetSeek !== null && targetSeek > 0) {
          audio.currentTime = targetSeek;
          currentTimeRef.current = targetSeek;
          setCurrentTime(targetSeek);
          pendingSeekTimeRef.current = null;
        }

        if (shouldPlayRef.current) {
          void playAudioSafely(audio, requestId);
        } else {
          setIsBuffering(false);
        }
      };

      const handleFragLoaded = () => {
        if (requestIdRef.current !== requestId || hlsRef.current !== hls) {
          return;
        }

        if (isAwaitingRecoveryRef.current) {
          isAwaitingRecoveryRef.current = false;
          hasReloadedPlaylistRef.current = false;
          hasRestartedPlaybackRef.current = false;
        }
      };

      const handleError = (_event: Events.ERROR, data: ErrorData) => {
        if (requestIdRef.current !== requestId || hlsRef.current !== hls) {
          return;
        }
        if (!data.fatal) {
          return;
        }

        const savedTime =
          audio.currentTime > 0
            ? audio.currentTime
            : pendingSeekTimeRef.current ?? currentTimeRef.current ?? 0;

        if (data.type === Hls.ErrorTypes.NETWORK_ERROR) {
          const isManifestNotFound =
            (data.details === Hls.ErrorDetails.MANIFEST_LOAD_ERROR ||
              data.details === Hls.ErrorDetails.LEVEL_LOAD_ERROR) &&
            data.response?.code === 404;

          if (isManifestNotFound) {
            if (!hasRestartedPlaybackRef.current) {
              hasRestartedPlaybackRef.current = true;
              isAwaitingRecoveryRef.current = true;
              pendingSeekTimeRef.current = savedTime > 0 ? savedTime : null;
              setIsBuffering(true);
              void restartPlayback(track, requestId, savedTime);
              return;
            }

            failPlayback(TRACK_UNAVAILABLE_ERROR);
            return;
          }

          if (!hasReloadedPlaylistRef.current && activePlaylistUrlRef.current) {
            hasReloadedPlaylistRef.current = true;
            isAwaitingRecoveryRef.current = true;
            pendingSeekTimeRef.current = savedTime > 0 ? savedTime : null;
            setIsBuffering(true);
            hls.loadSource(activePlaylistUrlRef.current);
            hls.startLoad(savedTime > 0 ? savedTime : -1);
            return;
          }

          failPlayback(PLAYBACK_FAILED_ERROR);
          return;
        }

        failPlayback(PLAYBACK_FAILED_ERROR);
      };

      hls.on(Hls.Events.MANIFEST_PARSED, handleManifestParsed);
      hls.on(Hls.Events.FRAG_LOADED, handleFragLoaded);
      hls.on(Hls.Events.ERROR, handleError);
      hls.loadSource(resolvedPlaylistUrl);
      hls.attachMedia(audio);
      return;
    }

    if (audio.canPlayType('application/vnd.apple.mpegurl')) {
      audio.src = resolvedPlaylistUrl;
      if (resumeTime > 0) {
        audio.currentTime = resumeTime;
        currentTimeRef.current = resumeTime;
        setCurrentTime(resumeTime);
      }
      if (shouldPlayRef.current) {
        void playAudioSafely(audio, requestId);
      } else {
        setIsBuffering(false);
      }
      return;
    }

    failPlayback(HLS_UNSUPPORTED_ERROR);
  };

  const loadTrack = async (track: TrackDto) => {
    const audio = audioRef.current!;
    const requestId = ++requestIdRef.current;

    shouldPlayRef.current = true;
    hasLoadedSourceRef.current = false;
    hasReloadedPlaylistRef.current = false;
    hasRestartedPlaybackRef.current = false;
    isAwaitingRecoveryRef.current = false;
    activePlaylistUrlRef.current = null;
    pendingSeekTimeRef.current = null;

    destroyHls();
    clearAudioSource(audio);

    currentTrackRef.current = track;
    setCurrentTrack(track);
    setError(null);
    setIsPreview(false);
    isPreviewRef.current = false;
    setCurrentTime(0);
    currentTimeRef.current = 0;
    const initialDuration = track.durationSeconds || 0;
    setDuration(initialDuration);
    durationRef.current = initialDuration;
    setIsPlaying(false);
    setIsBuffering(true);

    try {
      const playback = await streamingService.startPlayback(track.id);
      if (requestIdRef.current !== requestId) {
        return;
      }

      setIsPreview(playback.isPreview);
      isPreviewRef.current = playback.isPreview;

      const resolvedUrl = resolvePlaylistUrl(playback.playlistUrl);
      activePlaylistUrlRef.current = resolvedUrl;
      attachStream(track, resolvedUrl, requestId, 0);
    } catch (err) {
      if (requestIdRef.current !== requestId) {
        return;
      }

      hasLoadedSourceRef.current = false;
      shouldPlayRef.current = false;
      setIsPlaying(false);
      setIsBuffering(false);
      if (isHttpNotFound(err)) {
        setError(TRACK_UNAVAILABLE_ERROR);
      } else {
        setError(PLAYBACK_FAILED_ERROR);
      }
    }
  };

  useEffect(() => {
    const audio = audioRef.current!;

    const handleTimeUpdate = () => {
      const time = audio.currentTime || 0;
      currentTimeRef.current = time;
      setCurrentTime(time);
    };

    const handleDurationChange = () => {
      if (Number.isFinite(audio.duration) && audio.duration > 0) {
        durationRef.current = audio.duration;
        setDuration(audio.duration);
      }
    };

    const handleWaiting = () => {
      setIsBuffering(true);
    };

    const handleCanPlay = () => {
      setIsBuffering(false);
    };

    const handlePlaying = () => {
      setIsBuffering(false);
      setIsPlaying(true);
    };

    const handlePause = () => {
      setIsPlaying(false);
      setIsBuffering(false);
    };

    const handleEnded = () => {
      if (isPreviewRef.current) {
        shouldPlayRef.current = false;
        setIsPlaying(false);
        setIsBuffering(false);
        return;
      }

      if (repeatModeRef.current === 'one') {
        audio.currentTime = 0;
        currentTimeRef.current = 0;
        setCurrentTime(0);
        shouldPlayRef.current = true;
        void playAudioSafely(audio, requestIdRef.current);
        return;
      }

      nextTrackRef.current();
    };

    const handleAudioError = () => {
      if (hlsRef.current || !audio.getAttribute('src')) {
        return;
      }
      failPlayback(PLAYBACK_FAILED_ERROR);
    };

    audio.addEventListener('timeupdate', handleTimeUpdate);
    audio.addEventListener('loadedmetadata', handleDurationChange);
    audio.addEventListener('durationchange', handleDurationChange);
    audio.addEventListener('waiting', handleWaiting);
    audio.addEventListener('canplay', handleCanPlay);
    audio.addEventListener('playing', handlePlaying);
    audio.addEventListener('pause', handlePause);
    audio.addEventListener('ended', handleEnded);
    audio.addEventListener('error', handleAudioError);

    return () => {
      requestIdRef.current += 1;
      destroyHls();
      audio.removeEventListener('timeupdate', handleTimeUpdate);
      audio.removeEventListener('loadedmetadata', handleDurationChange);
      audio.removeEventListener('durationchange', handleDurationChange);
      audio.removeEventListener('waiting', handleWaiting);
      audio.removeEventListener('canplay', handleCanPlay);
      audio.removeEventListener('playing', handlePlaying);
      audio.removeEventListener('pause', handlePause);
      audio.removeEventListener('ended', handleEnded);
      audio.removeEventListener('error', handleAudioError);
      clearAudioSource(audio);
    };
  }, []);

  useEffect(() => {
    const audio = audioRef.current!;
    audio.muted = isMuted;
    audio.volume = isMuted ? 0 : volume;
  }, [volume, isMuted]);

  const playTrack = (track: TrackDto, newQueue?: TrackDto[]) => {
    if (newQueue && newQueue.length > 0) {
      queueRef.current = newQueue;
      setQueue(newQueue);
      const index = newQueue.findIndex((t) => t.id === track.id);
      const resolvedIndex = index !== -1 ? index : 0;
      queueIndexRef.current = resolvedIndex;
      setQueueIndex(resolvedIndex);
    } else {
      const existingIdx = queueRef.current.findIndex((t) => t.id === track.id);
      if (existingIdx !== -1) {
        queueIndexRef.current = existingIdx;
        setQueueIndex(existingIdx);
      } else {
        const updatedQueue = [...queueRef.current, track];
        queueRef.current = updatedQueue;
        setQueue(updatedQueue);
        const nextIdx = updatedQueue.length - 1;
        queueIndexRef.current = nextIdx;
        setQueueIndex(nextIdx);
      }
    }

    void loadTrack(track);
  };

  const togglePlay = () => {
    const track = currentTrackRef.current;
    if (!track) return;

    const audio = audioRef.current!;
    if (!hasLoadedSourceRef.current) {
      void loadTrack(track);
      return;
    }

    if (audio.paused) {
      shouldPlayRef.current = true;
      if (audio.ended) {
        audio.currentTime = 0;
        currentTimeRef.current = 0;
        setCurrentTime(0);
      }
      void playAudioSafely(audio, requestIdRef.current);
    } else {
      shouldPlayRef.current = false;
      audio.pause();
    }
  };

  const seek = (seconds: number) => {
    const audio = audioRef.current!;
    const maxDuration =
      Number.isFinite(audio.duration) && audio.duration > 0
        ? audio.duration
        : durationRef.current;
    const clamped =
      maxDuration > 0 ? Math.max(0, Math.min(seconds, maxDuration)) : Math.max(0, seconds);
    audio.currentTime = clamped;
    currentTimeRef.current = clamped;
    setCurrentTime(clamped);
  };

  const setVolume = (val: number) => {
    const clamped = Math.max(0, Math.min(val, 1));
    setVolumeState(clamped);
    if (clamped > 0 && isMuted) {
      setIsMuted(false);
    }
  };

  const toggleMute = () => {
    if (isMuted) {
      setIsMuted(false);
      setVolumeState(prevVolume > 0 ? prevVolume : 0.5);
    } else {
      setPrevVolume(volume);
      setIsMuted(true);
      setVolumeState(0);
    }
  };

  const toggleShuffle = () => {
    setIsShuffle((prev) => {
      const next = !prev;
      isShuffleRef.current = next;
      return next;
    });
  };

  const toggleRepeat = () => {
    setRepeatMode((prev) => {
      const next: RepeatMode = prev === 'off' ? 'all' : prev === 'all' ? 'one' : 'off';
      repeatModeRef.current = next;
      return next;
    });
  };

  const nextTrack = () => {
    const activeQueue = queueRef.current;
    if (activeQueue.length === 0) return;

    if (isShuffleRef.current) {
      const randomIndex = Math.floor(Math.random() * activeQueue.length);
      queueIndexRef.current = randomIndex;
      setQueueIndex(randomIndex);
      void loadTrack(activeQueue[randomIndex]);
      return;
    }

    const nextIndex = queueIndexRef.current + 1;
    if (nextIndex < activeQueue.length) {
      queueIndexRef.current = nextIndex;
      setQueueIndex(nextIndex);
      void loadTrack(activeQueue[nextIndex]);
    } else if (repeatModeRef.current === 'all') {
      queueIndexRef.current = 0;
      setQueueIndex(0);
      void loadTrack(activeQueue[0]);
    } else {
      shouldPlayRef.current = false;
      audioRef.current!.pause();
      setIsPlaying(false);
      setIsBuffering(false);
      seek(0);
    }
  };

  nextTrackRef.current = nextTrack;

  const prevTrack = () => {
    const activeQueue = queueRef.current;
    if (currentTimeRef.current > 3 || activeQueue.length === 0) {
      seek(0);
      return;
    }

    if (queueIndexRef.current > 0) {
      const prevIndex = queueIndexRef.current - 1;
      queueIndexRef.current = prevIndex;
      setQueueIndex(prevIndex);
      void loadTrack(activeQueue[prevIndex]);
    } else {
      seek(0);
    }
  };

  const toggleLikeTrack = (trackId: string) => {
    setLikedTrackIds((prev) =>
      prev.includes(trackId) ? prev.filter((id) => id !== trackId) : [...prev, trackId]
    );
  };

  const isLiked = (trackId: string) => likedTrackIds.includes(trackId);

  const addToQueue = (track: TrackDto) => {
    setQueue((prev) => {
      const updated = [...prev, track];
      queueRef.current = updated;
      return updated;
    });
  };

  return (
    <PlayerContext.Provider
      value={{
        currentTrack,
        isPlaying,
        isBuffering,
        volume,
        isMuted,
        currentTime,
        duration,
        repeatMode,
        isShuffle,
        queue,
        queueIndex,
        isPreview,
        error,
        playTrack,
        togglePlay,
        seek,
        setVolume,
        toggleMute,
        toggleShuffle,
        toggleRepeat,
        nextTrack,
        prevTrack,
        toggleLikeTrack,
        isLiked,
        addToQueue,
      }}
    >
      {children}
    </PlayerContext.Provider>
  );
};

export const usePlayer = (): PlayerContextType => {
  const context = useContext(PlayerContext);
  if (!context) {
    throw new Error('usePlayer must be used within a PlayerProvider');
  }
  return context;
};

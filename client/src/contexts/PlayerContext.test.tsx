import { act, cleanup, render, screen, waitFor } from '@testing-library/react';
import React from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { streamingService, StartPlaybackResponse } from '../services/streamingService';
import { TrackDto } from '../types/catalog.types';
import { PlayerProvider, usePlayer } from './PlayerContext';

type HlsHandler = (...args: unknown[]) => void;

interface MockHlsInstance {
  config: { xhrSetup?: (xhr: XMLHttpRequest) => void };
  handlers: Map<string, HlsHandler[]>;
  on: ReturnType<typeof vi.fn>;
  loadSource: ReturnType<typeof vi.fn>;
  attachMedia: ReturnType<typeof vi.fn>;
  startLoad: ReturnType<typeof vi.fn>;
  destroy: ReturnType<typeof vi.fn>;
  emit: (event: string, ...args: unknown[]) => void;
}

const hlsState = vi.hoisted(() => ({
  isSupported: true,
  instances: [] as MockHlsInstance[],
}));

vi.mock('hls.js', () => {
  const Events = {
    MANIFEST_PARSED: 'hlsManifestParsed',
    FRAG_LOADED: 'hlsFragLoaded',
    ERROR: 'hlsError',
  };

  const ErrorTypes = {
    NETWORK_ERROR: 'networkError',
    MEDIA_ERROR: 'mediaError',
  };

  const ErrorDetails = {
    MANIFEST_LOAD_ERROR: 'manifestLoadError',
    LEVEL_LOAD_ERROR: 'levelLoadError',
    FRAG_LOAD_ERROR: 'fragLoadError',
  };

  class MockHls {
    static isSupported = vi.fn(() => hlsState.isSupported);
    static Events = Events;
    static ErrorTypes = ErrorTypes;
    static ErrorDetails = ErrorDetails;

    config: { xhrSetup?: (xhr: XMLHttpRequest) => void };
    handlers = new Map<string, HlsHandler[]>();
    on = vi.fn((event: string, handler: HlsHandler) => {
      const list = this.handlers.get(event) ?? [];
      list.push(handler);
      this.handlers.set(event, list);
    });
    loadSource = vi.fn();
    attachMedia = vi.fn();
    startLoad = vi.fn();
    destroy = vi.fn();

    constructor(config: { xhrSetup?: (xhr: XMLHttpRequest) => void } = {}) {
      this.config = config;
      hlsState.instances.push(this as unknown as MockHlsInstance);
    }

    emit(event: string, ...args: unknown[]) {
      for (const handler of this.handlers.get(event) ?? []) {
        handler(...args);
      }
    }
  }

  return { default: MockHls, Events, ErrorTypes, ErrorDetails };
});

vi.mock('../services/streamingService', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../services/streamingService')>();
  return {
    ...actual,
    streamingService: {
      startPlayback: vi.fn(),
    },
  };
});

function createDeferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason?: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
}

function makeTrack(id: string, title = `Track ${id}`): TrackDto {
  return {
    id,
    title,
    artistId: `artist-${id}`,
    artistName: `Artist ${id}`,
    albumId: `album-${id}`,
    albumTitle: `Album ${id}`,
    durationSeconds: 180,
    playCount: 0,
    isExplicit: false,
  };
}

let latestAudio: HTMLAudioElement | null = null;
let latestPlayer: ReturnType<typeof usePlayer>;
let canPlayTypeResult: CanPlayTypeResult = '';

const Probe: React.FC = () => {
  const player = usePlayer();
  latestPlayer = player;
  return (
    <div>
      <span data-testid="track">{player.currentTrack?.id ?? 'none'}</span>
      <span data-testid="playing">{String(player.isPlaying)}</span>
      <span data-testid="buffering">{String(player.isBuffering)}</span>
      <span data-testid="preview">{String(player.isPreview)}</span>
      <span data-testid="error">{player.error ?? ''}</span>
      <span data-testid="time">{player.currentTime}</span>
      <span data-testid="queue-len">{player.queue.length}</span>
    </div>
  );
};

describe('PlayerContext', () => {
  const OriginalAudio = window.Audio;

  beforeEach(() => {
    hlsState.isSupported = true;
    hlsState.instances.length = 0;
    canPlayTypeResult = '';
    latestAudio = null;
    vi.clearAllMocks();

    vi.stubGlobal(
      'Audio',
      class FakeAudio extends OriginalAudio {
        constructor() {
          super();
          latestAudio = this;
          this.play = vi.fn(async () => {
            Object.defineProperty(this, 'paused', { value: false, configurable: true });
            this.dispatchEvent(new Event('playing'));
          });
          this.pause = vi.fn(() => {
            Object.defineProperty(this, 'paused', { value: true, configurable: true });
            this.dispatchEvent(new Event('pause'));
          });
          this.load = vi.fn();
          this.canPlayType = vi.fn(() => canPlayTypeResult);
        }
      }
    );
  });

  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
  });

  it('starts empty with no demo tracks', () => {
    render(
      <PlayerProvider>
        <Probe />
      </PlayerProvider>
    );

    expect(screen.getByTestId('track').textContent).toBe('none');
    expect(screen.getByTestId('queue-len').textContent).toBe('0');
    expect(screen.getByTestId('time').textContent).toBe('0');
    expect(screen.getByTestId('preview').textContent).toBe('false');
    expect(screen.getByTestId('error').textContent).toBe('');
  });

  it('ignores stale startPlayback responses during fast track changes and destroys old Hls instances', async () => {
    const first = createDeferred<StartPlaybackResponse>();
    const second = createDeferred<StartPlaybackResponse>();
    const third = createDeferred<StartPlaybackResponse>();

    vi.mocked(streamingService.startPlayback)
      .mockReturnValueOnce(first.promise)
      .mockReturnValueOnce(second.promise)
      .mockReturnValueOnce(third.promise);

    const trackA = makeTrack('a');
    const trackB = makeTrack('b');
    const trackC = makeTrack('c');

    render(
      <PlayerProvider>
        <Probe />
      </PlayerProvider>
    );

    act(() => {
      latestPlayer.playTrack(trackA);
      latestPlayer.playTrack(trackB);
    });

    await act(async () => {
      second.resolve({
        playbackId: 'pb-b',
        playlistUrl: '/api/v1/streaming/playbacks/pb-b/playlist.m3u8',
        isPreview: false,
        countAfterSeconds: 30,
      });
      await second.promise;
    });

    expect(hlsState.instances).toHaveLength(1);
    const hlsForB = hlsState.instances[0];
    expect(hlsForB.loadSource).toHaveBeenCalledWith(
      '/api/v1/streaming/playbacks/pb-b/playlist.m3u8'
    );

    // Ensure Hls never sends credentials / cookies to storage
    const fakeXhr = { withCredentials: true } as XMLHttpRequest;
    hlsForB.config.xhrSetup?.(fakeXhr);
    expect(fakeXhr.withCredentials).toBe(false);

    // Stale response for track A arrives late and must be ignored
    await act(async () => {
      first.resolve({
        playbackId: 'pb-a',
        playlistUrl: '/api/v1/streaming/playbacks/pb-a/playlist.m3u8',
        isPreview: true,
        countAfterSeconds: null,
      });
      await first.promise;
    });

    expect(screen.getByTestId('track').textContent).toBe('b');
    expect(screen.getByTestId('preview').textContent).toBe('false');
    expect(hlsState.instances).toHaveLength(1);

    // Switching again destroys the previous Hls instance
    act(() => {
      latestPlayer.playTrack(trackC);
    });
    expect(hlsForB.destroy).toHaveBeenCalledTimes(1);

    await act(async () => {
      third.resolve({
        playbackId: 'pb-c',
        playlistUrl: '/api/v1/streaming/playbacks/pb-c/playlist.m3u8',
        isPreview: false,
        countAfterSeconds: 30,
      });
      await third.promise;
    });

    expect(hlsState.instances).toHaveLength(2);
    expect(screen.getByTestId('track').textContent).toBe('c');
  });

  it('reloads the same playlist once on fatal segment error, resumes at the saved time, and stops instead of looping', async () => {
    const playlistUrl = '/api/v1/streaming/playbacks/pb-1/playlist.m3u8';
    vi.mocked(streamingService.startPlayback).mockResolvedValueOnce({
      playbackId: 'pb-1',
      playlistUrl,
      isPreview: false,
      countAfterSeconds: 30,
    });

    render(
      <PlayerProvider>
        <Probe />
      </PlayerProvider>
    );

    act(() => {
      latestPlayer.playTrack(makeTrack('1'));
    });

    await waitFor(() => expect(hlsState.instances).toHaveLength(1));
    const hls = hlsState.instances[0];

    act(() => {
      hls.emit('hlsManifestParsed');
      latestAudio!.currentTime = 42;
      latestAudio!.dispatchEvent(new Event('timeupdate'));
    });

    // First fatal segment error reloads the same playlist at 42s
    act(() => {
      hls.emit('hlsError', 'hlsError', {
        fatal: true,
        type: 'networkError',
        details: 'fragLoadError',
      });
    });

    expect(hls.loadSource).toHaveBeenCalledTimes(2);
    expect(hls.loadSource).toHaveBeenLastCalledWith(playlistUrl);
    expect(hls.startLoad).toHaveBeenCalledWith(42);
    expect(streamingService.startPlayback).toHaveBeenCalledTimes(1);

    // Reloaded manifest parses and seeks back to 42s
    act(() => {
      latestAudio!.currentTime = 0;
      hls.emit('hlsManifestParsed');
    });
    expect(latestAudio!.currentTime).toBe(42);

    // Second fatal segment error before any fragment loads stops with an error instead of looping
    act(() => {
      hls.emit('hlsError', 'hlsError', {
        fatal: true,
        type: 'networkError',
        details: 'fragLoadError',
      });
    });

    expect(hls.loadSource).toHaveBeenCalledTimes(2);
    expect(hls.destroy).toHaveBeenCalledTimes(1);
    expect(screen.getByTestId('playing').textContent).toBe('false');
    expect(screen.getByTestId('error').textContent).toBe(
      'Unable to play this track. Please try again.'
    );
  });

  it('calls startPlayback once and resumes when reloading the playlist returns 404, then stops if it 404s again', async () => {
    vi.mocked(streamingService.startPlayback)
      .mockResolvedValueOnce({
        playbackId: 'pb-old',
        playlistUrl: '/api/v1/streaming/playbacks/pb-old/playlist.m3u8',
        isPreview: false,
        countAfterSeconds: 30,
      })
      .mockResolvedValueOnce({
        playbackId: 'pb-new',
        playlistUrl: '/api/v1/streaming/playbacks/pb-new/playlist.m3u8',
        isPreview: false,
        countAfterSeconds: 30,
      });

    render(
      <PlayerProvider>
        <Probe />
      </PlayerProvider>
    );

    act(() => {
      latestPlayer.playTrack(makeTrack('1'));
    });

    await waitFor(() => expect(hlsState.instances).toHaveLength(1));
    const firstHls = hlsState.instances[0];

    act(() => {
      firstHls.emit('hlsManifestParsed');
      latestAudio!.currentTime = 57;
      latestAudio!.dispatchEvent(new Event('timeupdate'));
    });

    // Segment fails -> triggers same-playlist reload
    act(() => {
      firstHls.emit('hlsError', 'hlsError', {
        fatal: true,
        type: 'networkError',
        details: 'fragLoadError',
      });
    });

    // Reloading the playlist returns 404 -> calls startPlayback once
    act(() => {
      firstHls.emit('hlsError', 'hlsError', {
        fatal: true,
        type: 'networkError',
        details: 'manifestLoadError',
        response: { code: 404 },
      });
    });

    await waitFor(() => expect(hlsState.instances).toHaveLength(2));
    expect(streamingService.startPlayback).toHaveBeenCalledTimes(2);
    expect(firstHls.destroy).toHaveBeenCalledTimes(1);

    const secondHls = hlsState.instances[1];
    expect(secondHls.loadSource).toHaveBeenCalledWith(
      '/api/v1/streaming/playbacks/pb-new/playlist.m3u8'
    );

    act(() => {
      latestAudio!.currentTime = 0;
      secondHls.emit('hlsManifestParsed');
    });
    expect(latestAudio!.currentTime).toBe(57);

    // If the new playlist also 404s, stop with error instead of looping
    act(() => {
      secondHls.emit('hlsError', 'hlsError', {
        fatal: true,
        type: 'networkError',
        details: 'manifestLoadError',
        response: { code: 404 },
      });
    });

    expect(streamingService.startPlayback).toHaveBeenCalledTimes(2);
    expect(secondHls.destroy).toHaveBeenCalledTimes(1);
    expect(screen.getByTestId('error').textContent).toBe("This track isn't available");
  });

  it('sets isPreview from the API and stops cleanly at the end of a preview without advancing', async () => {
    const track1 = makeTrack('1');
    const track2 = makeTrack('2');

    vi.mocked(streamingService.startPlayback).mockResolvedValueOnce({
      playbackId: 'pb-preview',
      playlistUrl: '/api/v1/streaming/playbacks/pb-preview/playlist.m3u8',
      isPreview: true,
      countAfterSeconds: null,
    });

    render(
      <PlayerProvider>
        <Probe />
      </PlayerProvider>
    );

    act(() => {
      latestPlayer.playTrack(track1, [track1, track2]);
    });

    await waitFor(() => expect(hlsState.instances).toHaveLength(1));

    act(() => {
      hlsState.instances[0].emit('hlsManifestParsed');
    });

    await waitFor(() => {
      expect(screen.getByTestId('preview').textContent).toBe('true');
      expect(screen.getByTestId('playing').textContent).toBe('true');
    });

    act(() => {
      latestAudio!.dispatchEvent(new Event('ended'));
    });

    expect(screen.getByTestId('playing').textContent).toBe('false');
    expect(screen.getByTestId('track').textContent).toBe('1');
    expect(streamingService.startPlayback).toHaveBeenCalledTimes(1);
  });

  it('shows "This track isn\'t available" on 404 and clears error on the next track attempt', async () => {
    vi.mocked(streamingService.startPlayback)
      .mockRejectedValueOnce({ response: { status: 404 } })
      .mockResolvedValueOnce({
        playbackId: 'pb-2',
        playlistUrl: '/api/v1/streaming/playbacks/pb-2/playlist.m3u8',
        isPreview: false,
        countAfterSeconds: 30,
      });

    render(
      <PlayerProvider>
        <Probe />
      </PlayerProvider>
    );

    act(() => {
      latestPlayer.playTrack(makeTrack('missing'));
    });

    await waitFor(() => {
      expect(screen.getByTestId('error').textContent).toBe("This track isn't available");
      expect(screen.getByTestId('playing').textContent).toBe('false');
      expect(screen.getByTestId('buffering').textContent).toBe('false');
    });

    act(() => {
      latestPlayer.playTrack(makeTrack('ok'));
    });

    await waitFor(() => {
      expect(screen.getByTestId('error').textContent).toBe('');
      expect(screen.getByTestId('track').textContent).toBe('ok');
      expect(hlsState.instances).toHaveLength(1);
    });
  });

  it('falls back to native audio HLS source when hls.js is not supported', async () => {
    hlsState.isSupported = false;
    canPlayTypeResult = 'probably';

    const playlistUrl = '/api/v1/streaming/playbacks/pb-safari/playlist.m3u8';
    vi.mocked(streamingService.startPlayback).mockResolvedValueOnce({
      playbackId: 'pb-safari',
      playlistUrl,
      isPreview: false,
      countAfterSeconds: 30,
    });

    render(
      <PlayerProvider>
        <Probe />
      </PlayerProvider>
    );

    act(() => {
      latestPlayer.playTrack(makeTrack('safari'));
    });

    await waitFor(() => {
      expect(latestAudio!.getAttribute('src')).toBe(playlistUrl);
      expect(screen.getByTestId('playing').textContent).toBe('true');
    });
    expect(hlsState.instances).toHaveLength(0);
  });
});

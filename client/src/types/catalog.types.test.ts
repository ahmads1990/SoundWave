import { describe, expect, it } from 'vitest';
import { formatDuration, normalizeAlbumType, normalizeFileStatus } from './catalog.types';

describe('catalog.types helpers', () => {
  it('normalizes numeric and string AlbumType values', () => {
    expect(normalizeAlbumType(0)).toBe('Album');
    expect(normalizeAlbumType(1)).toBe('EP');
    expect(normalizeAlbumType(2)).toBe('Single');
    expect(normalizeAlbumType('EP')).toBe('EP');
    expect(normalizeAlbumType('single')).toBe('Single');
  });

  it('normalizes numeric and string FileStatus values', () => {
    expect(normalizeFileStatus(null)).toBeNull();
    expect(normalizeFileStatus(0)).toBe('PendingUpload');
    expect(normalizeFileStatus(2)).toBe('Processing');
    expect(normalizeFileStatus(3)).toBe('Available');
    expect(normalizeFileStatus(4)).toBe('Failed');
    expect(normalizeFileStatus('Available')).toBe('Available');
  });

  it('formats track durations cleanly', () => {
    expect(formatDuration(0)).toBe('0:00');
    expect(formatDuration(65)).toBe('1:05');
    expect(formatDuration(3661)).toBe('1:01:01');
  });
});

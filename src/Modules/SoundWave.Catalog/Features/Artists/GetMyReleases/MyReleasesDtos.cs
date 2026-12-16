using SoundWave.Catalog.Common;
using SoundWave.SharedKernel.Common;

namespace SoundWave.Catalog.Features.Artists.GetMyReleases;

/// <summary>
/// Studio dashboard response containing the artist's profile metadata and releases (drafts and published).
/// </summary>
internal record MyReleasesResponse(
    Guid ArtistId,
    string StageName,
    string? Bio,
    IReadOnlyList<MyReleaseDto> Releases);

/// <summary>
/// Summary of an artist's release including ordered track statuses for publish readiness checks.
/// </summary>
internal record MyReleaseDto(
    Guid Id,
    string Title,
    AlbumType AlbumType,
    bool IsPublished,
    DateTime? ReleaseDate,
    string? CoverImageUrl,
    string? Description,
    int TrackCount,
    DateTime CreatedDate,
    IReadOnlyList<MyReleaseTrackDto> Tracks);

/// <summary>
/// Per-track metadata and audio processing status for the Artist Studio.
/// </summary>
internal record MyReleaseTrackDto(
    Guid Id,
    string Title,
    int TrackNumber,
    int DurationSeconds,
    bool IsExplicit,
    FileStatus? FileStatus,
    string? FailureReason,
    DateTime? ProcessingStartedAt);

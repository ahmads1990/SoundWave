using SoundWave.SharedKernel.Common;

namespace SoundWave.SharedKernel.Web.Models.Requests;

/// <summary>
/// Paging and sorting query string values shared by list endpoints. All are optional.
/// </summary>
/// <remarks>
/// The properties are nullable only so <c>[AsParameters]</c> treats them as optional: it ignores
/// property defaults and rejects requests missing a non-nullable value. They never return null.
/// </remarks>
public record BasePaginatedRequest
{
    /// <summary>
    /// Zero-based page number. Falls back to the default when not sent.
    /// </summary>
    public int? PageIndex { get; init => field = value ?? SharedConstants.Pagination.DefaultPageIndex; } = SharedConstants.Pagination.DefaultPageIndex;

    /// <summary>
    /// Items per page. Falls back to the default when not sent.
    /// </summary>
    public int? PageSize { get; init => field = value ?? SharedConstants.Pagination.DefaultPageSize; } = SharedConstants.Pagination.DefaultPageSize;

    /// <summary>
    /// Field to sort by, or null for the endpoint's own order.
    /// </summary>
    public string? OrderBy { get; init; }

    /// <summary>
    /// Sort direction. Ascending when not sent.
    /// </summary>
    public SortingDirection? SortDirection { get; init => field = value ?? SortingDirection.Ascending; } = SortingDirection.Ascending;
}

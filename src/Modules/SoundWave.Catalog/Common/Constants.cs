using SoundWave.SharedKernel.Common;

namespace SoundWave.Catalog.Common;

internal static class Constants
{
    #region General

    internal const string SCHEMA_NAME = "Catalog";

    /// <summary>
    /// The root directory containing the module's email templates at runtime.
    /// </summary>
    internal static readonly string TEMPLATE_ROOT = Path.Combine(
        Path.GetDirectoryName(typeof(CatalogModule).Assembly.Location)!,
        "Templates",
        "Catalog"
    );

    #endregion

    #region ExternalTables

    /// <summary>
    /// Table and schema names owned by other modules and mapped by read-only lookups.
    /// </summary>
    internal static class ExternalTables
    {
        #region Constants

        /// <summary>
        /// Schema owning Identity user tables.
        /// </summary>
        internal const string AuthSchema = "Auth";

        /// <summary>
        /// Users table in the Auth schema.
        /// </summary>
        internal const string Users = "Users";

        /// <summary>
        /// User profiles table in the Auth schema.
        /// </summary>
        internal const string UserProfiles = "UserProfiles";

        #endregion
    }

    #endregion

    #region Jobs

    internal static class Jobs
    {
        internal const string DetectStuckProcessingTracksSection = "Jobs:DetectStuckProcessingTracks";
    }

    #endregion

    #region Tags

    internal static class Tags
    {
        internal const string Genres = "Genres";
        internal const string Albums = "Albums";
        internal const string Tracks = "Tracks";
        internal const string Artists = "Artists";
    }

    #endregion

    #region Email

    internal static class Email
    {
        internal static class Subjects
        {
            internal const string ArtistApproved = "Your SoundWave Artist Application Has Been Approved!";
            internal const string ArtistRejected = "Update on Your SoundWave Artist Application";
            internal const string ArtistSubmitted = "SoundWave Artist Application Received";
        }

        internal static class TemplateKeys
        {
            internal const string FullName = "FullName";
            internal const string Year = "Year";
            internal const string Reason = "Reason";
        }
    }

    #endregion

    #region Caching

    internal static class Caching
    {
        private const string GenresListPrefix = "catalog:genres:";
        internal const string GenresVersionKey = "catalog:v:genres";
        internal const int GenresListTtlMinutes = 60 * 24; // 24 hours

        private const string ArtistProfilePrefix = "catalog:artist:";
        internal const int ArtistProfileTtlMinutes = 60; // 1 hour

        private const string NewReleasesPrefix = "catalog:new-releases:";
        internal const string NewReleasesVersionKey = "catalog:v:new-releases";
        internal const int NewReleasesTtlMinutes = 15; // 15 minutes

        private const string AlbumsListPrefix = "catalog:albums:";
        internal const string AlbumsVersionKey = "catalog:v:albums";
        internal const int AlbumsListTtlMinutes = 10; // 10 minutes

        internal const int CacheVersionTtlDays = 30;

        internal static string GetListGenresKey(int pageIndex, int pageSize, string? name, GenreType? type, string? orderBy, SortingDirection sortDirection, string version = "0")
            => $"{GenresListPrefix}v:{version}:idx:{pageIndex}:sz:{pageSize}:name:{name}:type:{type}:order:{orderBy}:dir:{sortDirection}";

        internal static string GetArtistProfileKey(Guid artistId) => $"{ArtistProfilePrefix}{artistId}";

        internal static string GetNewReleasesKey(int pageIndex, int pageSize, int? genreId, AlbumType? albumType, int? daysOld, string version = "0")
            => $"{NewReleasesPrefix}v:{version}:idx:{pageIndex}:sz:{pageSize}:genre:{genreId}:type:{albumType}:days:{daysOld}";

        internal static string GetListAlbumsKey(int pageIndex, int pageSize, string? title, int? genreId, Guid? artistId, bool? isPublished, AlbumType? albumType, string? orderBy, SortingDirection sortDirection, string version = "0")
            => $"{AlbumsListPrefix}v:{version}:idx:{pageIndex}:sz:{pageSize}:title:{title}:genre:{genreId}:artist:{artistId}:pub:{isPublished}:type:{albumType}:order:{orderBy}:dir:{sortDirection}";
    }

    #endregion
}

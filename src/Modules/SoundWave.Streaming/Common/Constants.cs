namespace SoundWave.Streaming.Common;

/// <summary>
/// Fixed values used across the Streaming module.
/// </summary>
internal static class Constants
{
    #region General

    /// <summary>
    /// Database schema of the module's own tables.
    /// </summary>
    public const string SCHEMA_NAME = "Streaming";

    /// <summary>
    /// Tag that groups the module's endpoints in the API documentation.
    /// </summary>
    public const string MODULE_TAG = "Streaming";

    /// <summary>
    /// Role that may play unpublished albums.
    /// </summary>
    public const string AdminRole = "Admin";

    /// <summary>
    /// Schema that owns the tables behind the lookups.
    /// </summary>
    public const string CatalogSchemaName = "Catalog";

    #endregion

    #region Routes

    /// <summary>
    /// Named endpoints used to build URLs without duplicating route paths.
    /// </summary>
    internal static class Routes
    {
        #region Constants

        /// <summary>
        /// Route name for loading the HLS playlist of a started playback.
        /// </summary>
        public const string GetPlaybackHlsPlaylist = "GetPlaybackHlsPlaylist";

        #endregion
    }

    #endregion

    #region Http

    /// <summary>
    /// HTTP media types and cache header values used by Streaming endpoints.
    /// </summary>
    internal static class Http
    {
        #region Constants

        /// <summary>
        /// Media type required by HLS clients for M3U8 playlists.
        /// </summary>
        public const string PlaylistContentType = "application/vnd.apple.mpegurl";

        /// <summary>
        /// Prevents browsers from caching playlists containing expiring storage links.
        /// </summary>
        public const string NoStoreCacheControl = "no-store";

        #endregion
    }

    #endregion

    #region Caching

    /// <summary>
    /// Redis keys of the module.
    /// </summary>
    internal static class Caching
    {
        #region Constants

        private const string PlaybackPrefix = "streaming:playback:";

        #endregion

        #region Public Methods

        /// <summary>
        /// Key of one started playback.
        /// </summary>
        /// <param name="playbackId">The playback identifier.</param>
        /// <returns>The Redis key.</returns>
        public static string GetPlaybackKey(Guid playbackId) => $"{PlaybackPrefix}{playbackId:N}";

        #endregion
    }

    #endregion
}

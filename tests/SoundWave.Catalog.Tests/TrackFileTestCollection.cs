namespace SoundWave.Catalog.Tests;

/// <summary>
/// Serializes test classes that run <c>UPDATE</c> statements against <c>Catalog.TrackFiles</c> by <c>FileId</c>.
/// Running them in parallel inside uncommitted test transactions causes SQL Server lock deadlocks.
/// </summary>
public static class TrackFileTestCollection
{
    #region Constants

    /// <summary>Name of the xUnit collection shared by TrackFile integration test classes.</summary>
    public const string Name = "TrackFiles";

    #endregion
}

using Microsoft.EntityFrameworkCore;
using SoundWave.SharedKernel.Data;
using SoundWave.Streaming.Common;
using SoundWave.Streaming.Data.Lookups;

namespace SoundWave.Streaming.Data;

/// <summary>
/// Read-only EF Core context for the Streaming module.
/// </summary>
/// <param name="options">The context options.</param>
internal class StreamingReadDbContext(DbContextOptions<StreamingReadDbContext> options)
    : BaseModuleReadDbContext(options)
{
    /// <inheritdoc />
    protected override string SchemaName => Constants.SCHEMA_NAME;

    #region External Lookups

    /// <summary>
    /// Tracks owned by the Catalog module.
    /// </summary>
    public DbSet<TrackLookup> Tracks { get; set; } = default!;

    #endregion

    #region Private Methods

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Configured here, not in IEntityTypeConfiguration classes: AppDbContext would pick those up and migrate them.
        // The shared soft-delete filter only covers BaseEntity, so each lookup needs its own.
        modelBuilder.Entity<TrackLookup>(builder =>
        {
            builder.ToTable(Constants.ExternalTables.Tracks, Constants.ExternalTables.CatalogSchema);
            builder.HasKey(track => track.Id);
            builder.HasQueryFilter(track => !track.IsDeleted);
            builder.HasOne(track => track.Album).WithMany().HasForeignKey(track => track.AlbumId);
            builder.HasOne(track => track.TrackFile).WithOne().HasForeignKey<TrackFileLookup>(file => file.TrackId);
        });

        modelBuilder.Entity<TrackFileLookup>(builder =>
        {
            builder.ToTable(Constants.ExternalTables.TrackFiles, Constants.ExternalTables.CatalogSchema);
            builder.HasKey(file => file.TrackId);
            builder.HasQueryFilter(file => !file.IsDeleted);
            builder.Property(file => file.Status).HasConversion<string>();
        });

        modelBuilder.Entity<AlbumLookup>(builder =>
        {
            builder.ToTable(Constants.ExternalTables.Albums, Constants.ExternalTables.CatalogSchema);
            builder.HasKey(album => album.Id);
            builder.HasQueryFilter(album => !album.IsDeleted);
            builder.HasMany(album => album.AlbumArtists).WithOne().HasForeignKey(link => link.AlbumId);
        });

        modelBuilder.Entity<AlbumArtistLookup>(builder =>
        {
            builder.ToTable(Constants.ExternalTables.AlbumArtists, Constants.ExternalTables.CatalogSchema);
            builder.HasKey(link => new { link.AlbumId, link.ArtistId });
            builder.HasOne(link => link.Artist).WithMany().HasForeignKey(link => link.ArtistId);
        });

        modelBuilder.Entity<ArtistLookup>(builder =>
        {
            builder.ToTable(Constants.ExternalTables.Artists, Constants.ExternalTables.CatalogSchema);
            builder.HasKey(artist => artist.Id);
            builder.HasQueryFilter(artist => !artist.IsDeleted);
        });
    }

    #endregion
}

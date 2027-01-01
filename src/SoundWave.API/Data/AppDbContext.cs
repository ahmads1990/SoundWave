using Microsoft.EntityFrameworkCore;
using SoundWave.Catalog;
using SoundWave.Playlist;
using SoundWave.SharedKernel.Data;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web;
using SoundWave.SharedKernel.Storage;

namespace SoundWave.API.Data;

// Single shared context — owns all EF migrations for the entire solution.
// Each module's IEntityTypeConfiguration<T> files declare their own schema via ToTable("X", "Schema").
public class AppDbContext : DbContext
{
    #region Fields

    private readonly ICurrentUserService _currentUserService;

    #endregion

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUserService currentUserService)
        : base(options)
    {
        _currentUserService = currentUserService;
    }

    #region Public Methods

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId;

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedBy = currentUserId;
                entry.Entity.CreatedDate = DateTime.UtcNow;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedBy = currentUserId;
                entry.Entity.UpdatedDate = DateTime.UtcNow;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }

    #endregion

    #region Private Methods

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // MassTransit outbox/inbox tables in SharedKernel schema
        modelBuilder.AddMassTransitOutboxEntities();

        // SharedKernel entities (e.g. FileMetadata)
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SharedKernelDbContext).Assembly);

        // Identity module (dev demo users are seeded at startup in Development only)
        modelBuilder.ApplyConfigurationsFromAssembly(Identity.IdentityModule.Assembly);

        // Catalog module
        modelBuilder.ApplyConfigurationsFromAssembly(CatalogModule.Assembly);

        // Playlist module
        modelBuilder.ApplyConfigurationsFromAssembly(PlaylistModule.Assembly);

        // Streaming module — uncomment in Phase 2
        // modelBuilder.ApplyConfigurationsFromAssembly(StreamingModule.Assembly);

        // Social module — uncomment in Phase 3
        // modelBuilder.ApplyConfigurationsFromAssembly(SocialModule.Assembly);

        // Analytics module — uncomment in Phase 4
        // modelBuilder.ApplyConfigurationsFromAssembly(AnalyticsModule.Assembly);
    }

    #endregion
}

using System.Reflection;
using MassTransit.EntityFrameworkCoreIntegration;
using Microsoft.EntityFrameworkCore;
using SoundWave.SharedKernel.Entities;
using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.SharedKernel.Data;

/// <summary>
/// Abstract base EF Core context for write operations within a module.
/// Automatically handles:
/// - Setting the module's database schema (<see cref="SchemaName"/>)
/// - Applying entity configurations from the derived context's assembly
/// - Configuring MassTransit outbox entities in the shared schema
/// - Automatic audit stamping (CreatedBy, CreatedDate, UpdatedBy, UpdatedDate) on <see cref="BaseEntity"/>
/// </summary>
public abstract class BaseModuleDbContext : DbContext
{
    private readonly ICurrentUserService _currentUserService;
    private readonly SharedKernelDbContext? _outboxDbContext;

    /// <summary>
    /// The database schema name to which all tables of this module belong.
    /// </summary>
    protected abstract string SchemaName { get; }

    protected BaseModuleDbContext(
        DbContextOptions options,
        ICurrentUserService currentUserService,
        SharedKernelDbContext? outboxDbContext = null) : base(options)
    {
        _currentUserService = currentUserService;
        _outboxDbContext = outboxDbContext;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Scope module tables to the module schema
        modelBuilder.HasDefaultSchema(SchemaName);

        // Auto-discover and apply all IEntityTypeConfiguration<T> in the derived context's assembly
        modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly);

        // MassTransit transactional outbox tables mapped to SharedKernel schema
        modelBuilder.AddMassTransitOutboxEntities();

        // Global soft-delete filter for all BaseEntity types
        modelBuilder.ApplySoftDeleteQueryFilters();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId;
        var now = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedBy = currentUserId;
                entry.Entity.CreatedDate = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedBy = currentUserId;
                entry.Entity.UpdatedDate = now;
            }
        }

        StageSharedOutboxEntries();

        return base.SaveChangesAsync(cancellationToken);
    }

    private void StageSharedOutboxEntries()
    {
        if (_outboxDbContext is null || ReferenceEquals(this, _outboxDbContext) || !_outboxDbContext.ChangeTracker.HasChanges())
            return;

        var outboxStates = _outboxDbContext.ChangeTracker.Entries<OutboxState>()
            .Where(e => e.State == EntityState.Added)
            .ToList();

        foreach (var entry in outboxStates)
        {
            var entity = entry.Entity;
            entry.State = EntityState.Detached;
            Set<OutboxState>().Add(entity);
        }

        var outboxMessages = _outboxDbContext.ChangeTracker.Entries<OutboxMessage>()
            .Where(e => e.State == EntityState.Added)
            .ToList();

        foreach (var entry in outboxMessages)
        {
            var entity = entry.Entity;
            entry.State = EntityState.Detached;
            entity.SequenceNumber = 0;
            Set<OutboxMessage>().Add(entity);
        }
    }
}

internal static class SoftDeleteModelBuilderExtensions
{
    internal static void ApplySoftDeleteQueryFilters(this ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(BaseEntity).IsAssignableFrom(entityType.ClrType) && entityType.BaseType is null)
            {
                typeof(SoftDeleteModelBuilderExtensions)
                    .GetMethod(nameof(SetSoftDeleteFilter), BindingFlags.NonPublic | BindingFlags.Static)!
                    .MakeGenericMethod(entityType.ClrType)
                    .Invoke(null, [modelBuilder]);
            }
        }
    }

    private static void SetSoftDeleteFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : BaseEntity
        => modelBuilder.Entity<TEntity>().HasQueryFilter(e => !e.IsDeleted);
}

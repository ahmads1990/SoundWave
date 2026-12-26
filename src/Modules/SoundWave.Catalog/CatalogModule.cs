using FluentValidation;
using Hangfire;
using MassTransit;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SoundWave.Catalog.Configs;
using SoundWave.Catalog.Data;
using SoundWave.Catalog.Data.IRepository;
using SoundWave.Catalog.Data.Repository;
using SoundWave.Catalog.Jobs;
using SoundWave.Catalog.Services;
using SoundWave.SharedKernel;
using SoundWave.SharedKernel.Common;
using System.Reflection;
using SoundWave.SharedKernel.Web;

namespace SoundWave.Catalog;

/// <summary>
/// Assembly marker for the Catalog module.
/// Used for MediatR registration, FluentValidation scanning, and endpoint auto-discovery.
/// </summary>
public static class CatalogModule
{
    public static Assembly Assembly => typeof(CatalogModule).Assembly;

    /// <summary>
    /// Queue of uploaded tracks waiting to be converted.
    /// </summary>
    public const string TrackProcessingQueue = "catalog-track-processing";

    /// <summary>
    /// Registers all MassTransit consumers for the Catalog module.
    /// </summary>
    public static void RegisterConsumers(IBusRegistrationConfigurator configurator)
    {
        configurator.AddConsumer<Messaging.Consumers.ArtistApplicationSubmittedEmailConsumer>();
        configurator.AddConsumer<Messaging.Consumers.ArtistApplicationApprovedEmailConsumer>();
        configurator.AddConsumer<Messaging.Consumers.ArtistApplicationRejectedEmailConsumer>();
        configurator.AddConsumer<Messaging.Consumers.ProcessTrackAudioConsumer, Messaging.Consumers.ProcessTrackAudioQueueDefinition>();
    }

    /// <summary>
    /// Registers Catalog module services into the DI container.
    /// </summary>
    /// <remarks>
    /// Both <see cref="CatalogDbContext"/> (write) and <see cref="CatalogReadDbContext"/> (read)
    /// currently share the same connection string. To point the read context at a read replica,
    /// replace <c>GetDefaultConnectionString()</c> here with a separate config key — zero handler changes needed.
    /// </remarks>
    public static IServiceCollection AddCatalogModuleServices(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetDefaultConnectionString();

        // Write context — full EF tracking, used by command handlers
        services.AddDbContext<CatalogDbContext>(options =>
            options.UseSqlServer(connectionString));

        // Read context — NoTracking declared here at registration, throws on SaveChanges, used by query handlers
        services.AddDbContext<CatalogReadDbContext>(options =>
        {
            options.UseSqlServer(connectionString);
            options.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
        });

        // Repository registrations
        services.AddScoped(typeof(ICatalogRepository<>), typeof(CatalogRepository<>));
        services.AddScoped(typeof(ICatalogReadRepository<>), typeof(CatalogReadRepository<>));
        services.AddScoped<ITrackFileRepository, TrackFileRepository>();

        // Audio processing
        services.Configure<AudioProcessingConfig>(configuration.GetSection(AudioProcessingConfig.SectionName));
        services.AddScoped<IAudioTranscodingService, FFmpegAudioTranscodingService>();

        // Stuck-track detector job
        services.Configure<DetectStuckProcessingTracksConfig>(configuration.GetSection(DetectStuckProcessingTracksConfig.SectionPath));
        services.AddScoped<IDetectStuckProcessingTracksJob, DetectStuckProcessingTracksJob>();

        // Validators scanning
        services.AddValidatorsFromAssembly(Assembly, includeInternalTypes: true);

        return services;
    }

    /// <summary>
    /// Scans the Catalog assembly for all <see cref="IEndpoint"/> implementations and maps them.
    /// </summary>
    public static void MapEndpoints(IEndpointRouteBuilder app)
    {
        var endpoints = Assembly.GetTypes()
            .Where(t => typeof(IEndpoint).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface)
            .Select(Activator.CreateInstance)
            .Cast<IEndpoint>();

        foreach (var endpoint in endpoints)
            endpoint.Map(app);
    }

    /// <summary>
    /// Registers Catalog recurring background jobs with Hangfire.
    /// </summary>
    public static IApplicationBuilder AddCatalogRecurringJobs(this IApplicationBuilder app, IConfiguration configuration)
    {
        var jobConfig = configuration.GetSection(DetectStuckProcessingTracksConfig.SectionPath).Get<DetectStuckProcessingTracksConfig>()
            ?? new DetectStuckProcessingTracksConfig();

        RecurringJob.AddOrUpdate<IDetectStuckProcessingTracksJob>(
            jobConfig.JobId,
            job => job.ExecuteAsync(CancellationToken.None),
            jobConfig.CronExpression);

        return app;
    }
}

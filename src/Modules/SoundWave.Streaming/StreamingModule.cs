using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SoundWave.SharedKernel;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Web;
using SoundWave.Streaming.Configs;
using SoundWave.Streaming.Data;
using SoundWave.Streaming.Data.IRepository;
using SoundWave.Streaming.Data.Repository;
using SoundWave.Streaming.Services;
using System.Reflection;

namespace SoundWave.Streaming;

/// <summary>
/// Entry point of the Streaming module.
/// </summary>
public static class StreamingModule
{
    /// <summary>
    /// The module assembly, used to find handlers and endpoints.
    /// </summary>
    public static Assembly Assembly => typeof(StreamingModule).Assembly;

    #region Public Methods

    /// <summary>
    /// Registers the services of the Streaming module.
    /// </summary>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddStreamingModuleServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<StreamingConfig>(configuration.GetSection(StreamingConfig.SectionName));

        services.AddDbContext<StreamingReadDbContext>(options =>
        {
            options.UseSqlServer(configuration.GetDefaultConnectionString());
            options.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
        });

        services.AddScoped<IPlayableTrackRepository, PlayableTrackRepository>();
        services.AddScoped<IPlaybackCacheService, PlaybackCacheService>();
        services.AddScoped<IHlsPlaylistSigningService, HlsPlaylistSigningService>();

        return services;
    }

    /// <summary>
    /// Maps every <see cref="IEndpoint"/> of the Streaming module.
    /// </summary>
    /// <param name="app">The route builder to map into.</param>
    public static void MapEndpoints(IEndpointRouteBuilder app)
    {
        var endpoints = Assembly.GetTypes()
            .Where(type => typeof(IEndpoint).IsAssignableFrom(type) && !type.IsAbstract && !type.IsInterface)
            .Select(Activator.CreateInstance)
            .Cast<IEndpoint>();

        foreach (var endpoint in endpoints)
            endpoint.Map(app);
    }

    #endregion
}

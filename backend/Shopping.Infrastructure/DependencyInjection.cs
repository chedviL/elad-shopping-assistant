using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shopping.Application.Abstractions;
using Shopping.Application.Catalog;
using Shopping.Application.Catalog.Storefront;
using Shopping.Application.Conversations;
using Shopping.Application.Search;
using Shopping.Application.Search.Structured;
using Shopping.Infrastructure.AiService;
using Shopping.Infrastructure.Persistence;

namespace Shopping.Infrastructure;

public static class DependencyInjection
{
    public const string DatabaseHealthCheckName = "database";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        // Scoped (one per request): DbContext is not thread-safe.
        // Configuration is resolved when the context is created (not at registration), so every
        // configuration source — including test overrides — is already in place.
        services.AddDbContext<ShoppingDbContext>((sp, options) =>
        {
            var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString("Shopping");
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException(
                    "Connection string 'ConnectionStrings:Shopping' is not configured (see .env.example).");
            options.UseNpgsql(connectionString, npgsql => npgsql.UseVector());
        });

        services.AddScoped<ISkeletonItemRepository, SkeletonItemRepository>();
        services.AddScoped<ICatalogStore, CatalogStore>();
        services.AddScoped<ICatalogQueries, CatalogQueries>();
        services.AddScoped<IStorefrontQueries, StorefrontQueries>();
        services.AddScoped<IStructuredSearchQueries, StructuredSearchQueries>();
        services.AddScoped<ISearchIndexQueries, SearchIndexQueries>();
        services.AddScoped<IDatabaseProbe, DatabaseProbe>();
        services.AddScoped<IConversationStore, ConversationStore>();
        services.AddScoped<IProductImageLookup, ProductImageLookup>();
        services.AddSingleton<IImageUrlSigner, NoImageUrlSigner>(); // GCS signing: after the IAM grant (docs/IMAGES.md)

        services.AddOptions<AiServiceOptions>()
            .BindConfiguration(AiServiceOptions.SectionName)
            .Validate(o => Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out _), "AiService:BaseUrl must be an absolute URL.")
            .Validate(o => o.TimeoutSeconds is > 0 and <= 300, "AiService:TimeoutSeconds must be 1..300.")
            .Validate(o => o.AuthMode is "static" or "google", "AiService:AuthMode must be static or google.")
            .Validate(o => o.AuthMode != "google" || Uri.TryCreate(o.Audience, UriKind.Absolute, out _),
                "AiService:Audience must be the AI service URL in google mode.")
            .ValidateOnStart();

        services.AddHttpClient<IAiServiceClient, AiServiceClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<AiServiceOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
            if (options.AuthMode == "static" && !string.IsNullOrEmpty(options.ServiceToken))
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ServiceToken);
        }).AddHttpMessageHandler(sp =>
        {
            var options = sp.GetRequiredService<IOptions<AiServiceOptions>>().Value;
            return options.AuthMode == "google"
                ? new GoogleIdTokenHandler(options.Audience, sp.GetRequiredService<TimeProvider>())
                : new PassThroughHandler();
        });

        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>(DatabaseHealthCheckName, tags: ["ready"]);
        return services;
    }
}

/// <summary>No-op handler (static mode): keeps one client pipeline for both modes.</summary>
internal sealed class PassThroughHandler : DelegatingHandler;

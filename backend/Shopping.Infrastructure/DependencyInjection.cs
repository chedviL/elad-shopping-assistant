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
using Shopping.Infrastructure.Images;
using Shopping.Infrastructure.Persistence;

namespace Shopping.Infrastructure;

public static partial class DependencyInjection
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
        services.AddScoped<Identity.AuthSessionStore>();
        AddImageSigning(services);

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

    /// <summary>Images:Signer=none (placeholders) or gcs (V4 signed URLs through IAM signBlob, docs/IMAGES.md).</summary>
    private static void AddImageSigning(IServiceCollection services)
    {
        services.AddOptions<ImageSigningOptions>()
            .BindConfiguration(ImageSigningOptions.SectionName)
            .Validate(o => o.Signer is ImageSigningOptions.SignerNone or ImageSigningOptions.SignerGcs, "Images:Signer must be none or gcs.")
            .Validate(o => o.Signer != ImageSigningOptions.SignerGcs || BucketName().IsMatch(o.Bucket), "Images:Bucket must be a bucket name.")
            .Validate(o => o.Signer != ImageSigningOptions.SignerGcs || o.ServiceAccount.EndsWith(".iam.gserviceaccount.com", StringComparison.Ordinal),
                "Images:ServiceAccount must be a service account email.")
            .Validate(o => o.Credentials is ImageSigningOptions.CredentialsMetadata or ImageSigningOptions.CredentialsAdcFile
                    or ImageSigningOptions.CredentialsTokenFile,
                "Images:Credentials must be metadata, adc-file or token-file.")
            .Validate(o => o.Signer != ImageSigningOptions.SignerGcs || o.Credentials != ImageSigningOptions.CredentialsTokenFile
                || !string.IsNullOrWhiteSpace(o.TokenFile), "Images:TokenFile is required with token-file credentials.")
            .Validate(o => o.Signer != ImageSigningOptions.SignerGcs || o.Credentials != ImageSigningOptions.CredentialsAdcFile
                || !string.IsNullOrWhiteSpace(o.AdcFile), "Images:AdcFile is required with adc-file credentials.")
            .Validate(o => o.UrlLifetimeMinutes is >= 5 and <= 720, "Images:UrlLifetimeMinutes must be 5..720.")
            .Validate(o => o.TimeoutSeconds is > 0 and <= 60, "Images:TimeoutSeconds must be 1..60.")
            .Validate(o => o.MaxParallelSignatures is > 0 and <= 32, "Images:MaxParallelSignatures must be 1..32.")
            .ValidateOnStart();
        services.AddHttpClient(GcsImageUrlSigner.HttpClientName, (sp, client) =>
            client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<ImageSigningOptions>>().Value.TimeoutSeconds));
        services.AddSingleton<IImageUrlSigner>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<ImageSigningOptions>>().Value;
            if (options.Signer != ImageSigningOptions.SignerGcs) return new NoImageUrlSigner();
            var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(GcsImageUrlSigner.HttpClientName);
            var clock = sp.GetRequiredService<TimeProvider>();
            return new GcsImageUrlSigner(http, new GoogleAccessTokenSource(http, options, clock), options, clock,
                sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<GcsImageUrlSigner>>());
        });
    }

    [System.Text.RegularExpressions.GeneratedRegex("^[a-z0-9][a-z0-9._-]{1,220}[a-z0-9]$")]
    private static partial System.Text.RegularExpressions.Regex BucketName();
}

/// <summary>No-op handler (static mode): keeps one client pipeline for both modes.</summary>
internal sealed class PassThroughHandler : DelegatingHandler;

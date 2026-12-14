using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Shopping.Api;
using Shopping.Api.Authentication;
using Shopping.Api.Diagnostics;
using Shopping.Api.Middleware;
using Shopping.Api.PublicApi;
using Shopping.Application.Conversations;
using Shopping.Application.Catalog;
using Shopping.Application.Catalog.Import;
using Shopping.Application.Catalog.Storefront;
using Shopping.Application.Search;
using Shopping.Application.Search.Structured;
using Shopping.Application.Skeleton;
using Shopping.Infrastructure;
using Shopping.Infrastructure.Identity;
using Shopping.Infrastructure.Persistence;
using Shopping.Infrastructure.Seed;

var builder = WebApplication.CreateBuilder(args);

// ---- Composition root ----
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddSingleton(TimeProvider.System);
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 1 * 1024 * 1024);

builder.Services.AddInfrastructure();
builder.Services.AddScoped<SkeletonToolService>();
builder.Services.AddScoped<SkeletonRunService>();
builder.Services.AddScoped<SystemStatusService>();
// Catalog (Phase 2): write use cases, attribute registry, search documents, import.
builder.Services.AddScoped<SearchDocumentService>();
builder.Services.AddScoped<CategoryService>();
builder.Services.AddScoped<AttributeRegistryService>();
builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<CatalogImportService>();
// Storefront (Phase 5): public read-only catalog for Angular (no AI).
builder.Services.AddScoped<StorefrontService>();
// Phase 4 G1/G2: structured search tools (no LLM, no embeddings).
builder.Services.AddScoped<StructuredSearchService>();
builder.Services.AddScoped<GetProductsService>();
builder.Services.AddScoped<FinalizeService>();
builder.Services.AddScoped<SearchIndexService>();
// One embedding space for the whole index (model + dimensions + profile); validated at startup, not on the first request.
builder.Services.AddOptions<EmbeddingSpaceOptions>().BindConfiguration(EmbeddingSpaceOptions.SectionName)
    .Validate(o => { o.Validate(); return true; }).ValidateOnStart();
builder.Services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<EmbeddingSpaceOptions>>().Value);

builder.Services.AddOptions<DiagnosticsOptions>().BindConfiguration(DiagnosticsOptions.SectionName);
builder.Services.AddInternalServiceAuthentication(builder.Configuration);

// End users: Identity accounts, session cookie + server-side sessions, anti-forgery, shared Data Protection keys.
builder.Services.AddUserAuthentication(builder.Configuration);
builder.Services.AddOptions<DemoAccountsOptions>().BindConfiguration(DemoAccountsOptions.SectionName);

// Public chat API: server-side conversations per signed-in user, rate limits.
builder.Services.AddOptions<ConversationOptions>().BindConfiguration(ConversationOptions.SectionName);
builder.Services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ConversationOptions>>().Value);
builder.Services.AddScoped<ConversationService>();
builder.Services.AddOptions<PublicApiOptions>().BindConfiguration(PublicApiOptions.SectionName);
builder.Services.AddPublicRateLimiting();
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
{
    // Cloud Run's front end terminates TLS and appends the client address and the scheme; only the rightmost hop is
    // trusted. The scheme matters: the Secure anti-forgery cookie refuses a request it does not see as HTTPS.
    o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
        | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = 1;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();
StartupGuards.Validate(app);

// ---- HTTP pipeline ----
if (app.Configuration.GetValue<bool>("PublicApi:TrustForwardedHeaders")) app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseSecurityHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseStorefrontFiles();
app.UseUnmatchedNotFound();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();

// Liveness: the process answers. Readiness: PostgreSQL + pgvector are usable.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();
app.MapControllers();
app.MapStorefrontFallback();

// Local development convenience only. Cloud deployments run migrations as a separate, controlled step.
if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ShoppingDbContext>().Database.MigrateAsync();
}

// The public demo accounts (DemoAccounts:Enabled): created when missing, never reset (docs/AUTHENTICATION.md).
var demo = await DemoAccountSeeder.SeedAsync(app.Services, CancellationToken.None);
if (demo.Created + demo.Existing > 0)
    app.Logger.LogInformation("Demo accounts: {Created} created, {Existing} already present", demo.Created, demo.Existing);

// Development only: idempotent, insert-only load of the small deterministic catalog (Seed/dev-catalog.json).
if (app.Configuration.GetValue<bool>("Database:SeedDevelopmentCatalog"))
{
    var report = await DevelopmentCatalogSeeder.SeedAsync(app.Services, CancellationToken.None);
    app.Logger.LogInformation(
        "Development catalog seed: {Products} products, {Categories} categories, {Attributes} attributes created; {Skipped} existing entries skipped",
        report.ProductsCreated, report.CategoriesCreated, report.AttributesCreated, report.Skipped.Count);
}

await app.RunAsync();

/// <summary>Exposed for WebApplicationFactory in integration tests.</summary>
public partial class Program;

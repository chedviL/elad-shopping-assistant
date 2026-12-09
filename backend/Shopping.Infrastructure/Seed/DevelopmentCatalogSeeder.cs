using Microsoft.Extensions.DependencyInjection;
using Shopping.Application.Catalog.Import;

namespace Shopping.Infrastructure.Seed;

/// <summary>
/// Loads the small deterministic development catalog (Seed/dev-catalog.json, embedded) through the
/// regular import use case. Idempotent: existing natural keys are skipped, nothing is overwritten.
/// Development only (StartupGuards refuses Database:SeedDevelopmentCatalog elsewhere).
/// </summary>
public static class DevelopmentCatalogSeeder
{
    private const string ResourceName = "Shopping.Infrastructure.Seed.dev-catalog.json";

    public static async Task<CatalogImportFile> LoadAsync(CancellationToken ct)
    {
        await using var stream = typeof(DevelopmentCatalogSeeder).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} not found.");
        return await CatalogImportJson.ReadAsync(stream, ct);
    }

    public static async Task<CatalogImportReport> SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var importer = scope.ServiceProvider.GetRequiredService<CatalogImportService>();
        return await importer.ImportAsync(await LoadAsync(ct), ct);
    }
}

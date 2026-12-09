using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shopping.Application.Catalog;
using Shopping.Application.Catalog.Import;
using Shopping.Application.Search;
using Shopping.CatalogTool.Validation;
using Shopping.Domain.Common;
using Shopping.Domain.Search;
using Shopping.Infrastructure;
using Shopping.Infrastructure.Persistence;

namespace Shopping.CatalogTool;

internal static class Commands
{
    public const string ConnectionVariable = "CATALOG_DB_CONNECTION";

    // =========================================================================================== validate
    public static Task<int> ValidateAsync(CommandLine cli)
    {
        var (report, _, _) = Validate(cli, importing: false);
        Write(cli, report.ToJson());
        PrintSummary(report);
        return Task.FromResult(report.Counts.Errors == 0 ? 0 : 1);
    }

    private static (ValidationReport Report, RegistryBundle Registry, (LoadedFile File, CatalogImportFile? Data) Products) Validate(CommandLine cli, bool importing)
    {
        var started = DateTimeOffset.UtcNow;
        var clock = Stopwatch.StartNew();
        var registry = RegistryBundle.Load(cli.Required("--registry"));
        var issues = new List<ValidationIssue>(registry.Issues);
        var inputs = new List<InputFile>(registry.Inputs);

        var files = new List<LoadedFile>();
        if (cli.Optional("--release") is { } releaseDir)
        {
            var release = ReleaseBundle.Load(releaseDir);
            inputs.Add(new InputFile(release.Manifest.Name, release.Manifest.Sha256));
            files.Add(release.ProductsFile);
            if (release.ContractVersion != registry.Rules.ContractVersion)
                issues.Add(new ValidationIssue("R-08", Severity.Error, release.Manifest.Name, "$.contractVersion", "release",
                    "The release and the registry were made from different contract versions.", registry.Rules.ContractVersion, release.ContractVersion));
            // Same contract text = same hash with LF or CRLF line endings (the generator records both).
            if (release.ContractSha256 != registry.ContractSha256Lf && release.ContractSha256 != registry.ContractSha256Crlf
                && release.ContractSha256 != registry.ContractSha256Raw)
                issues.Add(new ValidationIssue("R-08", Severity.Error, release.Manifest.Name, "$.contractSha256", "release",
                    "The release was generated against another contract text than the registry.", registry.ContractSha256Raw, release.ContractSha256));
        }
        else if (importing) throw new InputException("import needs --release <dir> (files are verified against the release manifest).");
        files.AddRange(cli.All("--products").Select(LoadedFile.Read));
        if (files.Count == 0) throw new InputException("Nothing to validate: give --release <dir> or --products <file>.");

        var typed = new List<(string, CatalogImportFile)>();
        (LoadedFile, CatalogImportFile?) first = default;
        foreach (var file in files)
        {
            inputs.Add(new InputFile(file.Name, file.Sha256));
            var (data, structural) = StructuralChecks.Check(file, registry.ProductsSchema);
            issues.AddRange(structural);
            if (data is not null) typed.Add((file.Name, data));
            if (first == default) first = (file, data);
        }

        var mode = (cli.Optional("--mode") ?? "final") switch
        {
            "final" => CatalogValidator.Mode.Final,
            "batch" => CatalogValidator.Mode.Batch,
            var m => throw new InputException($"--mode must be final or batch, not '{m}'."),
        };
        if (importing && mode != CatalogValidator.Mode.Final) throw new InputException("import always validates in --mode final.");

        var validator = new CatalogValidator(registry.Rules, registry.Registry, registry.RegistryFile.Name);
        var outcome = validator.Validate(typed, new CatalogValidator.Options(mode, cli.Flag("--allow-pending-images")));
        issues.AddRange(outcome.Issues);

        var (kept, suppressed) = ApplySuppressions(issues, cli.Optional("--suppressions"), inputs);
        var report = new ValidationReport
        {
            Mode = mode == CatalogValidator.Mode.Final ? "final" : "batch",
            StartedAt = started,
            Inputs = inputs,
            Counts = new ReportCounts(kept.Count(i => i.Severity == Severity.Error), kept.Count(i => i.Severity == Severity.Warning), suppressed.Count,
                outcome.Products, outcome.Variants, outcome.Images),
            Issues = kept,
            SuppressedWarnings = suppressed,
            Stats = outcome.Stats,
            Coverage = outcome.Coverage,
            DurationMs = clock.ElapsedMilliseconds,
        };
        return (report, registry, first);
    }

    /// <summary>
    /// Warnings the release owner marked as intended, matched by rule + entity (+ path when given). Only warnings can be
    /// suppressed; a suppression that matches nothing is itself reported, so the file cannot silently go stale.
    /// </summary>
    private static (List<ValidationIssue> Kept, List<ValidationIssue> Suppressed) ApplySuppressions(List<ValidationIssue> issues, string? path, List<InputFile> inputs)
    {
        if (path is null) return (issues, []);
        var file = LoadedFile.Read(path);
        inputs.Add(new InputFile(file.Name, file.Sha256));
        SuppressionsFile parsed;
        try { parsed = JsonSerializer.Deserialize<SuppressionsFile>(file.Bytes, CatalogImportJson.Options) ?? throw new InputException("Empty suppressions file."); }
        catch (JsonException ex) { throw new InputException($"{file.Name} is not valid: {ex.Message}"); }

        var kept = new List<ValidationIssue>();
        var suppressed = new List<ValidationIssue>();
        var used = new HashSet<SuppressionEntry>();
        foreach (var issue in issues)
        {
            var match = issue.Severity == Severity.Warning
                ? parsed.Suppressions.FirstOrDefault(s => s.RuleId == issue.RuleId && s.Entity == issue.Entity && (s.Path is null || s.Path == issue.Path))
                : null;
            if (match is null) kept.Add(issue);
            else { suppressed.Add(issue with { Message = issue.Message + " [suppressed: " + match.Reason + "]" }); used.Add(match); }
        }
        foreach (var unused in parsed.Suppressions.Where(s => !used.Contains(s)))
            kept.Add(new ValidationIssue("SUP-01", Severity.Warning, file.Name, null, unused.Entity, "Suppression matches no warning (remove it).", null, unused.RuleId));
        return (kept, suppressed);
    }

    private sealed record SuppressionsFile(int FormatVersion, IReadOnlyList<SuppressionEntry> Suppressions);

    private sealed record SuppressionEntry(string RuleId, string Entity, string? Path, string Reason);

    // =========================================================================================== import
    public static async Task<int> ImportAsync(CommandLine cli, CancellationToken ct)
    {
        var dryRun = cli.Flag("--dry-run");
        var (report, registry, products) = Validate(cli, importing: true);
        PrintSummary(report);
        if (report.Counts.Errors > 0 || products.Data is null)
        {
            Write(cli, report.ToJson());
            Console.WriteLine("import: not started - validation has errors.");
            return 1;
        }

        await using var services = BuildServices(cli);
        var clock = Stopwatch.StartNew();
        var result = new Dictionary<string, object?>
        {
            ["tool"] = "catalog-tool import",
            ["dryRun"] = dryRun,
            ["startedAt"] = DateTimeOffset.UtcNow,
            ["validation"] = report,
        };

        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ShoppingDbContext>();
            var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
            if (pending.Count > 0)
                throw new InputException($"The target database has {pending.Count} pending migration(s); run 'catalog-tool migrate' first.");

            var checks = await DatabaseChecks.RunAsync(scope.ServiceProvider.GetRequiredService<ICatalogStore>(), registry.Registry,
                registry.RegistryFile.Name, products.Data, products.File.Name, ct);
            result["databaseChecks"] = new { issues = checks.Issues, checks.ExistingRegistryEntities, checks.ProductsAlreadyImported };
            if (checks.Issues.Count > 0)
            {
                foreach (var issue in checks.Issues) Console.WriteLine($"  {issue.RuleId} {issue.Entity}: {issue.Message} expected={issue.Expected} actual={issue.Actual}");
                Write(cli, JsonSerializer.Serialize(result, ValidationReport.JsonOptions));
                Console.WriteLine("import: not started - the target database conflicts with the files (U-11/U-12).");
                return 1;
            }
            if (checks.ProductsAlreadyImported) Console.WriteLine("U-11 info: every product of the file already exists; the products file will be skipped.");
        }

        try
        {
            IReadOnlyList<CatalogImportReport> reports;
            using (var scope = services.CreateScope())
            {
                var importer = scope.ServiceProvider.GetRequiredService<CatalogImportService>();
                if (dryRun)
                    reports = await importer.DryRunAsync([registry.Registry, products.Data], ct);
                else
                {
                    // Contract §16.2: the registry in one transaction, then each products file in its own.
                    var registryReport = await importer.ImportAsync(registry.Registry, ct);
                    using var productsScope = services.CreateScope();
                    var productsReport = await productsScope.ServiceProvider.GetRequiredService<CatalogImportService>().ImportAsync(products.Data, ct);
                    reports = [registryReport, productsReport];
                }
            }
            result["imports"] = reports.Select((r, i) => new { file = i == 0 ? registry.RegistryFile.Name : products.File.Name, report = r, skipped = r.Skipped.Count });
            result["importMs"] = clock.ElapsedMilliseconds;
            foreach (var (r, i) in reports.Select((r, i) => (r, i)))
                Console.WriteLine($"{(dryRun ? "dry-run" : "import")} {(i == 0 ? "registry" : "products")}: colors={r.ColorsCreated} sizes={r.SizesCreated} " +
                                  $"attributes={r.AttributesCreated} categories={r.CategoriesCreated} links={r.CategoryAttributesCreated} products={r.ProductsCreated} " +
                                  $"skipped={r.Skipped.Count} stages=[{string.Join(", ", r.Stages.Select(s => $"{s.Stage}:{s.Created}/{s.Milliseconds}ms"))}]");
            Console.WriteLine($"{(dryRun ? "dry-run (rolled back)" : "import (committed)")} total {clock.ElapsedMilliseconds} ms");
        }
        catch (DomainRuleException ex)
        {
            result["failure"] = new { ex.Code, ex.Message };
            Write(cli, JsonSerializer.Serialize(result, ValidationReport.JsonOptions));
            Console.WriteLine($"import failed and was rolled back: {ex.Code}: {ex.Message}");
            return 1;
        }

        using (var scope = services.CreateScope())
            result["databaseCounts"] = await CountsAsync(scope.ServiceProvider.GetRequiredService<ShoppingDbContext>(), ct);
        Console.WriteLine("database counts (read-only): " + JsonSerializer.Serialize(result["databaseCounts"]));
        Write(cli, JsonSerializer.Serialize(result, ValidationReport.JsonOptions));
        return 0;
    }

    private static async Task<Dictionary<string, long>> CountsAsync(ShoppingDbContext db, CancellationToken ct) => new()
    {
        ["colors"] = await db.Colors.LongCountAsync(ct),
        ["sizes"] = await db.Sizes.LongCountAsync(ct),
        ["attributeDefinitions"] = await db.AttributeDefinitions.LongCountAsync(ct),
        ["categories"] = await db.Categories.LongCountAsync(ct),
        ["categoryAttributes"] = await db.CategoryAttributes.LongCountAsync(ct),
        ["products"] = await db.Products.LongCountAsync(ct),
        ["activeProducts"] = await db.Products.LongCountAsync(p => p.IsActive, ct),
        ["variants"] = await db.ProductVariants.LongCountAsync(ct),
        ["images"] = await db.ProductImages.LongCountAsync(ct),
        ["searchDocuments"] = await db.ProductSearchDocuments.LongCountAsync(ct),
        ["searchDocumentsPending"] = await db.ProductSearchDocuments.LongCountAsync(d => d.IndexStatus == IndexStatus.Pending, ct),
        ["searchDocumentsCurrentBuilder"] = await db.ProductSearchDocuments.LongCountAsync(d => d.BuilderVersion == SearchDocumentBuilder.Version, ct),
    };

    // =========================================================================================== attach-images
    internal sealed record AttachmentsFile(int FormatVersion, IReadOnlyList<Attachment> Attachments);

    internal sealed record Attachment(string ProductSlug, string StorageKey, string ColorCode, string AltText, int DisplayOrder, bool IsPrimary);

    private static readonly string[] Views = ["front", "back", "side", "three_quarter", "top", "detail", "interior", "pair"];

    public static async Task<int> AttachImagesAsync(CommandLine cli, CancellationToken ct)
    {
        var file = LoadedFile.Read(cli.Required("--file"));
        AttachmentsFile parsed;
        try { parsed = JsonSerializer.Deserialize<AttachmentsFile>(file.Bytes, CatalogImportJson.Options) ?? throw new InputException("Empty attachments file."); }
        catch (JsonException ex) { throw new InputException($"{file.Name} is not valid: {ex.Message}"); }

        var dryRun = cli.Flag("--dry-run");
        await using var services = BuildServices(cli);
        var outcome = await AttachAsync(services, parsed, file.Name, dryRun, ct);
        var result = new Dictionary<string, object?>
        {
            ["tool"] = "catalog-tool attach-images", ["file"] = new InputFile(file.Name, file.Sha256), ["dryRun"] = dryRun,
            ["issues"] = outcome.Issues, ["added"] = outcome.Added, ["skippedIdentical"] = outcome.SkippedIdentical, ["failure"] = outcome.Failure,
        };
        Write(cli, JsonSerializer.Serialize(result, ValidationReport.JsonOptions));
        foreach (var issue in outcome.Issues) Console.WriteLine($"  {issue.RuleId} {issue.Entity} {issue.Path}: {issue.Message}");
        if (outcome.Failure is not null) { Console.WriteLine($"attach-images failed and was rolled back: {outcome.Failure}"); return 1; }
        if (outcome.Issues.Any(i => i.Severity == Severity.Error)) { Console.WriteLine("attach-images: not started - the file has errors."); return 1; }
        Console.WriteLine($"attach-images{(dryRun ? " (dry-run, rolled back)" : "")}: added={outcome.Added} skippedIdentical={outcome.SkippedIdentical}");
        return 0;
    }

    internal sealed record AttachOutcome(List<ValidationIssue> Issues, int Added, int SkippedIdentical, string? Failure);

    /// <summary>
    /// Validates the attachments against the file rules and the database, then adds them through
    /// <see cref="ProductService.AddImageAsync"/> in ONE transaction (all or none). Idempotent: a storageKey that
    /// already exists with identical data is skipped; with different data it is an error (never updated).
    /// </summary>
    internal static async Task<AttachOutcome> AttachAsync(IServiceProvider services, AttachmentsFile parsed, string fileName, bool dryRun, CancellationToken ct)
    {
        var issues = ValidateAttachments(parsed, fileName);
        var toAdd = new List<Attachment>();
        var skipped = 0;
        using (var scope = services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<ICatalogStore>();
            var snapshot = await store.LoadSnapshotAsync(ct);
            foreach (var (a, i) in parsed.Attachments.Select((a, i) => (a, i)))
            {
                var path = $"$.attachments[{i}]";
                var product = await store.FindProductBySlugAsync(a.ProductSlug, ct);
                if (product is null) { issues.Add(new ValidationIssue("I-08", Severity.Error, fileName, path, a.ProductSlug, "Product does not exist in the database.")); continue; }
                if (!product.Variants.Any(v => v.Color?.Code == a.ColorCode))
                    issues.Add(new ValidationIssue("I-08", Severity.Error, fileName, path + ".colorCode", a.ProductSlug, "Color is not one of the product's variant colors.", null, a.ColorCode));
                var existing = product.Images.FirstOrDefault(im => im.StorageKey == a.StorageKey);
                if (existing is not null)
                {
                    var color = snapshot.Colors.FirstOrDefault(c => c.Id == existing.ColorId)?.Code;
                    if (color == a.ColorCode && existing.AltText == HebrewText.Normalize(a.AltText) && existing.DisplayOrder == a.DisplayOrder && !existing.IsPrimary) skipped++;
                    else issues.Add(new ValidationIssue("I-08", Severity.Error, fileName, path, a.ProductSlug, "storageKey exists with different data (attachments are never updated)."));
                    continue;
                }
                if (product.Images.Any(im => im.DisplayOrder == a.DisplayOrder))
                    issues.Add(new ValidationIssue("I-08", Severity.Error, fileName, path + ".displayOrder", a.ProductSlug, "displayOrder already used by another image of the product."));
                toAdd.Add(a);
            }
        }
        if (issues.Any(i => i.Severity == Severity.Error)) return new AttachOutcome(issues, 0, skipped, null);

        using (var scope = services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<ICatalogStore>();
            var products = scope.ServiceProvider.GetRequiredService<ProductService>();
            async Task AddAll(CancellationToken tx)
            {
                foreach (var a in toAdd)
                    await products.AddImageAsync(a.ProductSlug, new ImageInput(a.StorageKey, a.ColorCode, a.AltText, a.DisplayOrder, false), tx);
            }
            try
            {
                if (dryRun) await store.InRolledBackTransactionAsync(AddAll, ct);
                else await store.InTransactionAsync(AddAll, ct);
            }
            catch (DomainRuleException ex)
            {
                return new AttachOutcome(issues, 0, skipped, $"{ex.Code}: {ex.Message}");
            }
        }
        return new AttachOutcome(issues, toAdd.Count, skipped, null);
    }

    /// <summary>I-08 / I-03 / U-08 on the attachments file itself (contract §14.5).</summary>
    internal static List<ValidationIssue> ValidateAttachments(AttachmentsFile parsed, string name)
    {
        var issues = new List<ValidationIssue>();
        if (parsed.FormatVersion != 1) issues.Add(new ValidationIssue("S-03", Severity.Error, name, "$.formatVersion", "file", "formatVersion must be 1."));
        foreach (var g in parsed.Attachments.GroupBy(a => a.StorageKey).Where(g => g.Count() > 1))
            issues.Add(new ValidationIssue("U-08", Severity.Error, name, "$.attachments", g.Key, "Duplicate storageKey."));
        foreach (var g in parsed.Attachments.GroupBy(a => (a.ProductSlug, a.DisplayOrder)).Where(g => g.Count() > 1))
            issues.Add(new ValidationIssue("I-08", Severity.Error, name, "$.attachments", g.Key.ProductSlug, "displayOrder must be unique within the product."));
        foreach (var (a, i) in parsed.Attachments.Select((a, i) => (a, i)))
        {
            var path = $"$.attachments[{i}]";
            if (a.IsPrimary) issues.Add(new ValidationIssue("I-08", Severity.Error, name, path + ".isPrimary", a.ProductSlug, "Attachments are never primary."));
            if (a.DisplayOrder < 1) issues.Add(new ValidationIssue("I-08", Severity.Error, name, path + ".displayOrder", a.ProductSlug, "displayOrder of an attachment starts at 1."));
            var prefix = $"catalog/products/{a.ProductSlug}/{a.DisplayOrder.ToString("00", CultureInfo.InvariantCulture)}-";
            var suffix = $"-{a.ColorCode}.webp";
            var view = a.StorageKey.StartsWith(prefix, StringComparison.Ordinal) && a.StorageKey.EndsWith(suffix, StringComparison.Ordinal) && a.StorageKey.Length > prefix.Length + suffix.Length
                ? a.StorageKey[prefix.Length..^suffix.Length] : null;
            if (view is null || !Views.Contains(view))
                issues.Add(new ValidationIssue("I-03", Severity.Error, name, path + ".storageKey", a.ProductSlug,
                    "storageKey must be catalog/products/{slug}/{NN}-{view}-{colorCode}.webp with NN = displayOrder.", prefix + "{view}" + suffix, a.StorageKey));
            var alt = HebrewText.Normalize(a.AltText);
            if (alt.Length is < 1 or > 200 || !HebrewText.ContainsHebrew(alt))
                issues.Add(new ValidationIssue("I-04", Severity.Error, name, path + ".altText", a.ProductSlug, "altText must be Hebrew, 1-200 characters."));
        }
        return issues;
    }

    internal static List<ValidationIssue> ValidateAttachmentsJson(byte[] json, string name) =>
        ValidateAttachments(JsonSerializer.Deserialize<AttachmentsFile>(json, CatalogImportJson.Options)!, name);

    // =========================================================================================== update-descriptions
    internal sealed record DescriptionChangelog(
        string From, string To, string ContractVersion, string ProductsScope, IReadOnlyDictionary<string, string> SlugRenames,
        IReadOnlyList<JsonElement> ModelPrefixChanges, int AddedSkuCount, int RemovedSkuCount, int RetainedSkuFieldChanges,
        bool BriefsChanged, IReadOnlyList<ChangelogProduct> Products);

    internal sealed record ChangelogProduct(string ModelPrefix, string Slug, IReadOnlyList<FieldChange> ProductFieldChanges, IReadOnlyList<string> Reason);

    internal sealed record FieldChange(string Op, string Path, string OldValue, string Value);

    internal sealed record DescriptionUpdateOutcome(
        List<ValidationIssue> Issues, DescriptionUpdateReport? Report, string? Failure, Dictionary<string, long>? Verification);

    /// <summary>
    /// A release that changes ONLY descriptionHe (e.g. R2.2) cannot be re-imported: the import is insert-only. This command
    /// validates the release like an import, checks that its changelog contains nothing but descriptionHe replacements that
    /// match the release, checks that the database holds the base catalog (U-11 all products present, U-12 registry
    /// identical), and then replaces the descriptions through <see cref="ProductService.UpdateDescriptionsAsync"/> in one
    /// transaction. The changelog's old value is the precondition for every product.
    /// </summary>
    public static async Task<int> UpdateDescriptionsAsync(CommandLine cli, CancellationToken ct)
    {
        var dryRun = cli.Flag("--dry-run");
        var (report, registry, products) = Validate(cli, importing: true);
        PrintSummary(report);
        var result = new Dictionary<string, object?> { ["tool"] = "catalog-tool update-descriptions", ["dryRun"] = dryRun, ["validation"] = report };
        if (report.Counts.Errors > 0 || products.Data is null)
        {
            Write(cli, JsonSerializer.Serialize(result, ValidationReport.JsonOptions));
            Console.WriteLine("update-descriptions: not started - validation has errors.");
            return 1;
        }

        var release = ReleaseBundle.Load(cli.Required("--release"));
        var changelogNames = release.ListedFiles.Where(n => n.StartsWith("catalog-changelog-", StringComparison.Ordinal)).ToList();
        if (changelogNames.Count != 1) throw new InputException($"Expected exactly one catalog-changelog-*.json in the release, found {changelogNames.Count}.");
        var changelogFile = LoadedFile.Read(Path.Combine(release.Directory, changelogNames[0]));
        DescriptionChangelog changelog;
        try { changelog = JsonSerializer.Deserialize<DescriptionChangelog>(changelogFile.Bytes, CatalogImportJson.Options) ?? throw new InputException("Empty changelog."); }
        catch (JsonException ex) { throw new InputException($"{changelogFile.Name} is not a description-only changelog: {ex.Message}"); }
        result["changelog"] = new InputFile(changelogFile.Name, changelogFile.Sha256);

        await using var services = BuildServices(cli);
        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ShoppingDbContext>();
            var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
            if (pending.Count > 0)
                throw new InputException($"The target database has {pending.Count} pending migration(s); run 'catalog-tool migrate' first.");
            var checks = await DatabaseChecks.RunAsync(scope.ServiceProvider.GetRequiredService<ICatalogStore>(), registry.Registry,
                registry.RegistryFile.Name, products.Data, products.File.Name, ct);
            result["databaseChecks"] = new { issues = checks.Issues, checks.ExistingRegistryEntities, checks.ProductsAlreadyImported };
            if (checks.Issues.Count > 0 || !checks.ProductsAlreadyImported)
            {
                foreach (var issue in checks.Issues) Console.WriteLine($"  {issue.RuleId} {issue.Entity}: {issue.Message}");
                Write(cli, JsonSerializer.Serialize(result, ValidationReport.JsonOptions));
                Console.WriteLine("update-descriptions: not started - the database must already hold every product of the release and the same registry.");
                return 1;
            }
        }

        var clock = Stopwatch.StartNew();
        var descriptions = (products.Data.Products ?? []).ToDictionary(p => p.Slug, p => p.DescriptionHe, StringComparer.Ordinal);
        var outcome = await UpdateDescriptionsCoreAsync(services, changelog, release.Release, descriptions, changelogFile.Name, dryRun, ct);
        result["issues"] = outcome.Issues;
        result["report"] = outcome.Report;
        result["failure"] = outcome.Failure;
        result["verification"] = outcome.Verification;
        result["updateMs"] = clock.ElapsedMilliseconds;
        foreach (var issue in outcome.Issues) Console.WriteLine($"  {issue.RuleId} {issue.Entity} {issue.Path}: {issue.Message}");
        if (outcome.Failure is null && outcome.Issues.Count == 0)
            using (var scope = services.CreateScope())
                result["databaseCounts"] = await CountsAsync(scope.ServiceProvider.GetRequiredService<ShoppingDbContext>(), ct);
        Write(cli, JsonSerializer.Serialize(result, ValidationReport.JsonOptions));

        if (outcome.Issues.Count > 0) { Console.WriteLine("update-descriptions: not started - the changelog is not a description-only change of this release."); return 1; }
        if (outcome.Failure is not null) { Console.WriteLine($"update-descriptions failed and was rolled back: {outcome.Failure}"); return 1; }
        var r = outcome.Report!;
        Console.WriteLine($"update-descriptions{(dryRun ? " (dry-run, rolled back)" : " (committed)")}: updated={r.Updated} alreadyCurrent={r.AlreadyCurrent} " +
                          $"documentsChanged={r.DocumentsChanged} ({clock.ElapsedMilliseconds} ms)");
        if (outcome.Verification is { } v)
            Console.WriteLine("verification (read-only): " + JsonSerializer.Serialize(v));
        Console.WriteLine("database counts (read-only): " + JsonSerializer.Serialize(result["databaseCounts"]));
        return 0;
    }

    /// <summary>Changelog checks, the update itself (dry run = rolled back) and a read-only verification of every product.</summary>
    internal static async Task<DescriptionUpdateOutcome> UpdateDescriptionsCoreAsync(IServiceProvider services, DescriptionChangelog changelog,
        string releaseName, IReadOnlyDictionary<string, string> releaseDescriptions, string fileName, bool dryRun, CancellationToken ct)
    {
        var issues = ValidateDescriptionChangelog(changelog, releaseName, releaseDescriptions, fileName);
        if (issues.Count > 0) return new DescriptionUpdateOutcome(issues, null, null, null);

        var changes = changelog.Products.Select(p => new DescriptionChange(p.Slug, p.ProductFieldChanges[0].OldValue, p.ProductFieldChanges[0].Value)).ToList();
        DescriptionUpdateReport? report = null;
        using (var scope = services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<ICatalogStore>();
            var productService = scope.ServiceProvider.GetRequiredService<ProductService>();
            try
            {
                if (dryRun) await store.InRolledBackTransactionAsync(async tx => report = await productService.UpdateDescriptionsAsync(changes, tx), ct);
                else report = await productService.UpdateDescriptionsAsync(changes, ct);
            }
            catch (DomainRuleException ex)
            {
                return new DescriptionUpdateOutcome(issues, null, $"{ex.Code}: {ex.Message}", null);
            }
        }
        if (dryRun) return new DescriptionUpdateOutcome(issues, report, null, null);

        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ShoppingDbContext>();
            var slugs = changes.Select(c => c.Slug).ToList();
            var rows = await db.Products.AsNoTracking().Where(p => slugs.Contains(p.Slug))
                .Join(db.ProductSearchDocuments.AsNoTracking(), p => p.Id, d => d.ProductId, (p, d) => new
                {
                    p.Slug, p.DescriptionHe, d.DocumentText, d.ContentHash, d.BuilderVersion, d.IndexStatus,
                })
                .ToListAsync(ct);
            var expected = changes.ToDictionary(c => c.Slug, c => c.NewDescriptionHe, StringComparer.Ordinal);
            var verification = new Dictionary<string, long>
            {
                ["products"] = changes.Count,
                ["withDocument"] = rows.Count,
                ["descriptionEqualsRelease"] = rows.Count(r => r.DescriptionHe == expected[r.Slug]),
                ["documentContainsDescription"] = rows.Count(r => r.DocumentText.Split('\n').Contains("תיאור: " + r.DescriptionHe)),
                ["documentHashMatchesText"] = rows.Count(r => r.ContentHash == SearchDocumentBuilder.Hash(r.DocumentText)),
                ["documentCurrentBuilder"] = rows.Count(r => r.BuilderVersion == SearchDocumentBuilder.Version),
                ["documentPending"] = rows.Count(r => r.IndexStatus == IndexStatus.Pending),
            };
            if (verification.Where(kv => kv.Key != "documentPending").Any(kv => kv.Value != changes.Count))
                return new DescriptionUpdateOutcome(issues, report, "verification_failed: " + JsonSerializer.Serialize(verification), verification);
            return new DescriptionUpdateOutcome(issues, report, null, verification);
        }
    }

    /// <summary>The changelog must describe exactly a descriptionHe-only change whose new values are the release's descriptions.</summary>
    internal static List<ValidationIssue> ValidateDescriptionChangelog(DescriptionChangelog changelog, string releaseName,
        IReadOnlyDictionary<string, string> releaseDescriptions, string name)
    {
        var issues = new List<ValidationIssue>();
        void Error(string? path, string entity, string message) => issues.Add(new ValidationIssue("CHG-01", Severity.Error, name, path, entity, message));
        if (changelog.To != releaseName) Error("$.to", "changelog", $"The changelog leads to {changelog.To}, not to the release {releaseName}.");
        if (changelog.SlugRenames.Count > 0 || changelog.ModelPrefixChanges.Count > 0 || changelog.AddedSkuCount != 0 || changelog.RemovedSkuCount != 0
            || changelog.RetainedSkuFieldChanges != 0 || changelog.BriefsChanged)
            Error("$", "changelog", "The changelog changes more than descriptions (renames, SKUs or briefs).");
        if (changelog.Products.Count == 0) Error("$.products", "changelog", "The changelog lists no products.");
        foreach (var g in changelog.Products.GroupBy(p => p.Slug, StringComparer.Ordinal).Where(g => g.Count() > 1))
            Error("$.products", g.Key, "Product listed more than once.");
        foreach (var (p, i) in changelog.Products.Select((p, i) => (p, i)))
        {
            var path = $"$.products[{i}]";
            if (p.ProductFieldChanges.Count != 1 || p.ProductFieldChanges[0] is not { Op: "replace", Path: "/descriptionHe" })
            {
                Error(path + ".productFieldChanges", p.Slug, "Only one 'replace /descriptionHe' change per product is allowed.");
                continue;
            }
            if (!releaseDescriptions.TryGetValue(p.Slug, out var released))
                Error(path + ".slug", p.Slug, "Product is not in the release.");
            else if (released != p.ProductFieldChanges[0].Value)
                Error(path + ".productFieldChanges[0].value", p.Slug, "The new value differs from the release's descriptionHe.");
            if (p.ProductFieldChanges[0].OldValue == p.ProductFieldChanges[0].Value)
                Error(path + ".productFieldChanges[0]", p.Slug, "Old and new value are identical.");
        }
        return issues;
    }

    // =========================================================================================== migrate
    public static async Task<int> MigrateAsync(CommandLine cli, CancellationToken ct)
    {
        await using var services = BuildServices(cli);
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShoppingDbContext>();
        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
        Console.WriteLine(pending.Count == 0 ? "migrate: database is up to date." : $"migrate: applying {string.Join(", ", pending)}");
        await db.Database.MigrateAsync(ct);
        Console.WriteLine("migrate: applied migrations = " + string.Join(", ", await db.Database.GetAppliedMigrationsAsync(ct)));
        return 0;
    }

    // =========================================================================================== plumbing
    /// <summary>
    /// The same composition as the API (Infrastructure + Application services). The connection string comes only from
    /// CATALOG_DB_CONNECTION, and its database must equal --target-database, so a tool run cannot hit the wrong database.
    /// </summary>
    private static ServiceProvider BuildServices(CommandLine cli)
    {
        var connection = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(connection)) throw new InputException($"Environment variable {ConnectionVariable} is not set.");
        var target = cli.Required("--target-database");
        var actual = new NpgsqlConnectionStringBuilder(connection).Database;
        if (!string.Equals(actual, target, StringComparison.Ordinal))
            throw new InputException($"{ConnectionVariable} points to database '{actual}', but --target-database is '{target}'.");

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Shopping"] = connection,
                ["AiService:BaseUrl"] = "http://unused.invalid", // the tool never calls the AI service
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(TimeProvider.System);
        services.AddInfrastructure();
        services.AddScoped<SearchDocumentService>();
        services.AddScoped<CategoryService>();
        services.AddScoped<AttributeRegistryService>();
        services.AddScoped<ProductService>();
        services.AddScoped<CatalogImportService>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static void Write(CommandLine cli, string json)
    {
        var path = cli.Optional("--report");
        if (path is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, json);
        Console.WriteLine($"report: {path}");
    }

    private static void PrintSummary(ValidationReport report)
    {
        Console.WriteLine($"validate ({report.Mode}): {report.Result} - errors={report.Counts.Errors} warnings={report.Counts.Warnings} " +
                          $"suppressed={report.Counts.SuppressedWarnings} products={report.Counts.Products} variants={report.Counts.Variants} images={report.Counts.Images} ({report.DurationMs} ms)");
        foreach (var g in report.Issues.GroupBy(i => (i.Severity, i.RuleId)).OrderBy(g => g.Key.Severity).ThenBy(g => g.Key.RuleId, StringComparer.Ordinal))
            Console.WriteLine($"  {g.Key.Severity.ToString().ToLowerInvariant()} {g.Key.RuleId} x{g.Count()}: {g.First().Message} ({g.First().Entity})");
        var failed = report.Coverage.Where(c => !c.Value.Ok).Select(c => c.Key).ToList();
        if (report.Coverage.Count > 0)
            Console.WriteLine($"  coverage F01-F26: {report.Coverage.Count - failed.Count}/{report.Coverage.Count} hold{(failed.Count > 0 ? " - failing: " + string.Join(",", failed) : "")}");
    }
}

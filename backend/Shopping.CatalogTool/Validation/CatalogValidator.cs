using System.Globalization;
using System.Text.Json;
using Shopping.Application.Catalog.Import;
using Shopping.Domain.Attributes;

namespace Shopping.CatalogTool.Validation;

/// <summary>
/// The catalog validator of contract v2.1 §15. It collects EVERY finding (no stop on the first error) and checks
/// business relations, not only shape. Rule ids are the contract's. Scalar limits below cite the contract section
/// they come from; tables (leaf codes, brands, prices, distribution) come from the generated catalog-rules.json.
/// The Domain rules themselves are exercised by the dry run (the real import, rolled back), not re-implemented here.
/// </summary>
internal sealed partial class CatalogValidator
{
    public enum Mode { Final, Batch }

    public sealed record Options(Mode Mode, bool AllowPendingImages);

    private readonly CatalogRules _rules;
    private readonly RegistryIndex _reg;
    private readonly string _registryFile;
    private readonly List<ValidationIssue> _issues = [];
    private readonly HashSet<string> _collections;

    public CatalogValidator(CatalogRules rules, CatalogImportFile registry, string registryFile)
    {
        _rules = rules;
        _reg = new RegistryIndex(registry);
        _registryFile = registryFile;
        _collections = rules.Collections.ToHashSet(StringComparer.Ordinal);
        Registry = registry;
    }

    public CatalogImportFile Registry { get; }

    public sealed record Outcome(
        IReadOnlyList<ValidationIssue> Issues,
        IReadOnlyDictionary<string, object> Stats,
        IReadOnlyDictionary<string, CoverageResult> Coverage,
        int Products, int Variants, int Images);

    public Outcome Validate(IReadOnlyList<(string File, CatalogImportFile Data)> productFiles, Options options)
    {
        ValidateRegistry();

        var products = new List<ProductView>();
        foreach (var (file, data) in productFiles)
        {
            foreach (var (name, list) in new (string, int)[]
                     {
                         ("colors", data.Colors?.Count ?? 0), ("sizes", data.Sizes?.Count ?? 0),
                         ("attributeDefinitions", data.AttributeDefinitions?.Count ?? 0), ("categories", data.Categories?.Count ?? 0),
                     })
                if (list != 0) Add("S-07", Severity.Error, file, $"$.{name}", "file", $"{name} must be [] in a products file (the registry is imported separately).");
            if (data.FormatVersion != CatalogImportFile.SupportedFormatVersion)
                Add("S-03", Severity.Error, file, "$.formatVersion", "file", "formatVersion must be 1.", "1", data.FormatVersion.ToString(CultureInfo.InvariantCulture));
            if ((data.Products?.Count ?? 0) == 0)
                Add("S-07", Severity.Error, file, "$.products", "file", "A products file must contain at least one product.");
            products.AddRange((data.Products ?? []).Select((p, i) => new ProductView(p, file, i, _reg)));
        }

        var state = new CatalogState();
        foreach (var p in products) ValidateProduct(p, state);
        ValidateAcrossProducts(products, state);
        ValidateImagesPipeline(products, options);
        var stats = Statistics(products, state);
        ValidateDistribution(products, state, stats, options.Mode);
        var coverage = options.Mode == Mode.Final ? Coverage(products) : new Dictionary<string, CoverageResult>();
        foreach (var (id, result) in coverage.Where(c => !c.Value.Ok))
            Add("C-09", Severity.Error, "catalog", null, id, $"Coverage claim {id} does not hold.", "true", result.Detail);

        return new Outcome(_issues, stats, coverage, products.Count, products.Sum(p => p.Variants.Count), products.Sum(p => p.Images.Count));
    }

    private void Add(string rule, Severity severity, string file, string? path, string entity, string message, string? expected = null, string? actual = null) =>
        _issues.Add(new ValidationIssue(rule, severity, file, path, entity, message, expected, actual));

    /// <summary>Cross-product bookkeeping filled while products are checked.</summary>
    private sealed class CatalogState
    {
        public readonly Dictionary<string, string> Slugs = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string> Skus = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string> StorageKeys = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string> Models = new(StringComparer.Ordinal);
        public readonly Dictionary<string, List<string>> Names = new(StringComparer.Ordinal);
        public readonly Dictionary<(string D, string T), List<int>> ModelNumbers = [];
        public readonly HashSet<string> OutsideBrandSpecialization = new(StringComparer.Ordinal);
        public readonly List<string> Modest = [];
    }

    // =========================================================================================== registry
    private void ValidateRegistry()
    {
        var f = _registryFile;
        var r = Registry;
        Duplicates(r.Colors ?? [], c => c.Code, "U-01", "colors", "color code");
        Duplicates(r.Sizes ?? [], s => $"{s.SizeSystem}/{s.Label}", "U-02", "sizes", "size");
        Duplicates(r.Sizes ?? [], s => $"{s.SizeSystem}/{s.SortOrder}", "U-03", "sizes", "size sortOrder");
        Duplicates(r.AttributeDefinitions ?? [], a => a.Key, "U-04", "attributeDefinitions", "attribute key");
        Duplicates(r.Categories ?? [], c => c.Slug, "U-05", "categories", "category slug");
        if ((r.Products?.Count ?? 0) != 0) Add("S-07", Severity.Error, f, "$.products", "file", "The registry file must have products: [].");

        foreach (var (c, i) in (r.Colors ?? []).Select((c, i) => (c, i)))
        {
            if (!_rules.ColorFamilies.Contains(c.ColorFamily))
                Add("B-01", Severity.Error, f, $"$.colors[{i}].colorFamily", c.Code, "colorFamily is not one of the 14 families.", string.Join("|", _rules.ColorFamilies), c.ColorFamily);
            if (c.Code == "general") Add("U-14", Severity.Error, f, $"$.colors[{i}].code", c.Code, "'general' is reserved for storage keys and cannot be a color code.");
            if (!_rules.ColorSkuAbbr.ContainsKey(c.Code)) Add("U-14", Severity.Error, f, $"$.colors[{i}].code", c.Code, "Color has no skuAbbr in the contract.");
        }
        foreach (var g in (r.Colors ?? []).GroupBy(c => c.HexCode.ToUpperInvariant()).Where(g => g.Count() > 1))
            Add("B-02", Severity.Warning, f, "$.colors", string.Join(",", g.Select(c => c.Code)), "Several colors share one hex code.", null, g.Key);
        foreach (var g in _rules.ColorSkuAbbr.GroupBy(x => x.Value).Where(g => g.Count() > 1))
            Add("U-14", Severity.Error, "catalog-rules.json", "$.colorSkuAbbr", g.Key, "skuAbbr is not unique.", null, string.Join(",", g.Select(x => x.Key)));

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (c, i) in (r.Categories ?? []).Select((c, i) => (c, i)))
        {
            if (c.ParentSlug is not null && !seen.Contains(c.ParentSlug))
                Add("R-01", Severity.Error, f, $"$.categories[{i}].parentSlug", c.Slug, "parentSlug must exist and appear earlier in the file.", null, c.ParentSlug);
            seen.Add(c.Slug);
            foreach (var link in c.Attributes ?? [])
                if (!_reg.Definitions.ContainsKey(link.Key))
                    Add("R-07", Severity.Error, f, $"$.categories[{i}].attributes", c.Slug, "Assigned attribute is not registered.", null, link.Key);
        }
        foreach (var c in r.Categories ?? [])
        {
            // Chain() stops when it revisits a category: if the top of the chain still has a known parent, there is a cycle.
            var top = _reg.Categories[_reg.Chain(c.Slug)[^1]];
            if (top.ParentSlug is not null && _reg.Categories.ContainsKey(top.ParentSlug))
                Add("R-02", Severity.Error, f, "$.categories", c.Slug, "Category tree has a cycle.");
            var keys = _reg.Chain(c.Slug).SelectMany(s => (_reg.Categories[s].Attributes ?? []).Select(a => a.Key)).ToList();
            foreach (var dup in keys.GroupBy(k => k).Where(g => g.Count() > 1))
                Add("R-07", Severity.Error, f, "$.categories", c.Slug, "Attribute assigned twice on one chain.", null, dup.Key);
        }
        foreach (var leaf in _rules.LeafCodes.Keys.Where(l => !_reg.Categories.ContainsKey(l)))
            Add("R-08", Severity.Error, f, "$.categories", leaf, "Leaf with an SKU code is missing from the registry.");

        foreach (var (a, i) in (r.AttributeDefinitions ?? []).Select((a, i) => (a, i)))
            if (a.Unit is not null && !AttributeUnits.IsSupported(a.Unit))
                Add("A-10", Severity.Error, f, $"$.attributeDefinitions[{i}].unit", a.Key, "Unit is not in the canonical list.", string.Join("|", AttributeUnits.All), a.Unit);
        var synonyms = (r.AttributeDefinitions ?? []).SelectMany(a => (a.Synonyms ?? []).Select(s => (Key: a.Key, Synonym: HebrewText.Normalize(s))));
        foreach (var g in synonyms.GroupBy(x => x.Synonym).Where(g => g.Select(x => x.Key).Distinct().Count() > 1))
            Add("A-11", Severity.Warning, f, "$.attributeDefinitions", string.Join(",", g.Select(x => x.Key).Distinct()), "Synonym shared by several attributes.", null, g.Key);
    }

    private void Duplicates<T>(IEnumerable<T> items, Func<T, string> key, string rule, string collection, string what)
    {
        foreach (var g in items.GroupBy(key).Where(g => g.Count() > 1))
            Add(rule, Severity.Error, _registryFile, $"$.{collection}", g.Key, $"Duplicate {what}.");
    }

    // =========================================================================================== products
    private static readonly HashSet<string> ModestLeaves = ["t-shirts", "shirts-blouses", "knitwear", "sweatshirts", "dresses", "skirts"];
    private static readonly HashSet<string> SleevedModestLeaves = ["t-shirts", "shirts-blouses", "knitwear", "sweatshirts", "dresses"];

    private void ValidateProduct(ProductView p, CatalogState state)
    {
        var f = p.File;
        var P = p.Path;
        var slug = p.Slug;

        if (!state.Slugs.TryAdd(slug, f)) Add("U-06", Severity.Error, f, P + ".slug", slug, "Duplicate product slug.");
        state.Names.TryAdd(HebrewText.Normalize(p.Data.NameHe), []);
        state.Names[HebrewText.Normalize(p.Data.NameHe)].Add(slug);

        foreach (var (field, value, max) in new[] { ("nameHe", p.Data.NameHe, 200), ("descriptionHe", p.Data.DescriptionHe, 4000) })
        {
            var normalized = HebrewText.Normalize(value);
            if (normalized.Length == 0 || normalized.Length > max)
                Add("S-04", Severity.Error, f, $"{P}.{field}", slug, $"{field} length after normalization must be 1-{max}.", null, normalized.Length.ToString(CultureInfo.InvariantCulture));
            if (value != normalized)
                Add("S-05", Severity.Warning, f, $"{P}.{field}", slug, $"{field} is not pre-normalized (NFC, single spaces, trimmed).");
        }

        // ---- R: primary and additional categories
        if (!_reg.Categories.ContainsKey(p.Leaf))
        {
            Add("R-03", Severity.Error, f, P + ".primaryCategorySlug", slug, "Unknown primary category.", null, p.Leaf);
            return;
        }
        if (!_rules.LeafCodes.ContainsKey(p.Leaf) || !_reg.Visible(p.Leaf) || p.Root == "collections")
            Add("R-03", Severity.Error, f, P + ".primaryCategorySlug", slug, "Primary category must be an active leaf with an SKU code, not a collection.", null, p.Leaf);

        var productAdditional = new List<string>();
        foreach (var s in p.Additional)
        {
            if (!_reg.Categories.ContainsKey(s)) { Add("R-04", Severity.Error, f, P + ".additionalCategorySlugs", slug, "Unknown additional category.", null, s); continue; }
            if (s == p.Leaf) Add("R-04", Severity.Error, f, P + ".additionalCategorySlugs", slug, "Additional category equals the primary category.", null, s);
            if (!_collections.Contains(s) && !_rules.LeafCodes.ContainsKey(s))
                Add("R-04", Severity.Error, f, P + ".additionalCategorySlugs", slug, "Additional category must be a collection or a product leaf with an SKU code.", null, s);
            if (_rules.LeafCodes.ContainsKey(s))
            {
                productAdditional.Add(s);
                if (_reg.Root(s) != p.Root) Add("B-21", Severity.Warning, f, P + ".additionalCategorySlugs", slug, "Additional product category is under another root.", null, s);
            }
            if (_reg.Chain(p.Leaf).Contains(s) || _reg.Subtree(s).Contains(p.Leaf))
                Add("R-09", Severity.Warning, f, P + ".additionalCategorySlugs", slug, "Additional category is an ancestor or descendant of the primary category.", null, s);
        }
        if (p.Additional.Count != p.Additional.Distinct().Count())
            Add("R-04", Severity.Error, f, P + ".additionalCategorySlugs", slug, "Duplicate additional categories.");
        if (productAdditional.Count > 2 || p.Additional.Count > 4)
            Add("B-22", Severity.Warning, f, P + ".additionalCategorySlugs", slug, "More than 2 additional product categories or more than 4 additional categories.", null, string.Join(",", p.Additional));

        ValidateAttributes(p);
        ValidateBusinessText(p, state);
        ValidateVariants(p, state);
        ValidateImages(p, state);
    }

    private void ValidateAttributes(ProductView p)
    {
        var f = p.File;
        var slug = p.Slug;
        var assigned = _reg.ChainAttributes(p.Leaf);
        foreach (var (key, value) in p.Attrs)
        {
            var path = $"{p.Path}.attributes.{key}";
            if (value.ValueKind == JsonValueKind.Null) { Add("A-06", Severity.Error, f, path, slug, "Attribute value is null (omit unknown values)."); continue; }
            if (!_reg.Definitions.TryGetValue(key, out var d)) { Add("A-04", Severity.Error, f, path, slug, "Unknown attribute key.", null, key); continue; }
            if (!assigned.ContainsKey(key)) Add("A-04", Severity.Error, f, path, slug, "Attribute is not assigned to the primary category chain.", null, $"{key} on {p.Leaf}");

            var codes = (d.AllowedValues ?? []).Select(a => a.Value).ToList();
            switch (d.DataType)
            {
                case "boolean" when value.ValueKind is not (JsonValueKind.True or JsonValueKind.False):
                    Add("A-01", Severity.Error, f, path, slug, $"{key} must be a boolean.", null, value.GetRawText()); break;
                case "integer" when value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out _):
                    Add("A-01", Severity.Error, f, path, slug, $"{key} must be an integer.", null, value.GetRawText()); break;
                case "decimal" when value.ValueKind != JsonValueKind.Number:
                    Add("A-01", Severity.Error, f, path, slug, $"{key} must be a number.", null, value.GetRawText()); break;
                case "text" when value.ValueKind != JsonValueKind.String:
                    Add("A-01", Severity.Error, f, path, slug, $"{key} must be text.", null, value.GetRawText()); break;
                case "enum" when value.ValueKind != JsonValueKind.String || !codes.Contains(value.GetString()!):
                    Add("A-02", Severity.Error, f, path, slug, $"{key} must be a code from allowedValues (not a label).", null, value.GetRawText()); break;
                case "enum_list":
                    var items = value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString()! : x.GetRawText()).ToList() : null;
                    if (items is null || items.Count == 0) { Add("A-03", Severity.Error, f, path, slug, $"{key} must be a non-empty list.", null, value.GetRawText()); break; }
                    var bad = items.Where(x => !codes.Contains(x)).ToList();
                    if (bad.Count > 0) Add("A-03", Severity.Error, f, path, slug, $"{key} contains values that are not allowed.", null, string.Join(",", bad));
                    if (items.Distinct().Count() != items.Count) Add("A-03", Severity.Error, f, path, slug, $"{key} contains duplicates.", null, string.Join(",", items));
                    var order = items.Where(codes.Contains).Select(x => codes.IndexOf(x)).ToList();
                    if (!order.SequenceEqual(order.Order())) Add("A-14", Severity.Warning, f, path, slug, $"{key} values are not in registry order.", null, string.Join(",", items));
                    break;
            }
        }
        foreach (var (key, required) in assigned)
            if (required && !p.Attrs.ContainsKey(key))
                Add("A-05", Severity.Error, f, p.Path + ".attributes", slug, $"Required attribute {key} is missing (required even on an inactive product).");

        // A-08 value counts (§6.1)
        foreach (var (key, min, max) in new[] { ("style", 1, 3), ("intended_use", 1, 3), ("target_audience", 1, 2) })
            if (p.Attrs.ContainsKey(key) && p.List(key).Count is var n && (n < min || n > max))
                Add("A-08", Severity.Error, f, $"{p.Path}.attributes.{key}", slug, $"{key} must have {min}-{max} values.", $"{min}-{max}", n.ToString(CultureInfo.InvariantCulture));
        var season = p.List("season");
        if (season.Contains("all_season") && season.Count > 1)
            Add("A-09", Severity.Error, f, $"{p.Path}.attributes.season", slug, "all_season cannot be combined with other seasons.", null, string.Join(",", season));

        // A-07 ranges and precision (§6.1)
        void Range(string key, decimal min, decimal max, decimal? step = null, int? maxDecimals = null)
        {
            if (p.Number(key) is not { } v) return;
            var path = $"{p.Path}.attributes.{key}";
            if (v < min || v > max) Add("A-07", Severity.Error, f, path, slug, $"{key} out of range.", $"{min.ToString(CultureInfo.InvariantCulture)}-{max.ToString(CultureInfo.InvariantCulture)}", v.ToString(CultureInfo.InvariantCulture));
            if (step is { } s && v / s % 1 != 0) Add("A-07", Severity.Error, f, path, slug, $"{key} must be a multiple of {s.ToString(CultureInfo.InvariantCulture)}.", null, v.ToString(CultureInfo.InvariantCulture));
            if (maxDecimals is { } md && v.Scale > md) Add("A-07", Severity.Error, f, path, slug, $"{key} has more than {md} decimals.", null, v.ToString(CultureInfo.InvariantCulture));
        }
        Range("heel_height_cm", 0, 12, step: 0.5m);
        if (p.Root == "footwear") Range("weight_g", 80, 1500);
        if (p.Root == "bags") Range("weight_g", 50, 3000);
        if (p.Leaf == "backpacks") Range("capacity_liters", 5, 40, maxDecimals: 1);
        if (p.Leaf == "travel-bags") Range("capacity_liters", 20, 120, maxDecimals: 1);
        Range("compartments", 1, 12);
        Range("card_slots", 1, 20);
        Range("max_laptop_inches", 11, 18);
        Range("height_cm", 1, 150);
        Range("width_cm", 0.5m, 200);
        Range("depth_cm", 0.5m, 80);
        Range("length_cm", 20, 250);

        var minimum = p.Root is "clothing" or "footwear" ? 8 : 6; // A-12
        if (p.Attrs.Count < minimum)
            Add("A-12", Severity.Warning, f, p.Path + ".attributes", slug, $"Only {p.Attrs.Count} attributes (at least {minimum} expected).");
        if (p.Text("care_instructions") is { } care && (HebrewText.Normalize(care).Length > 200 || !HebrewText.ContainsHebrew(care)))
            Add("A-13", Severity.Error, f, $"{p.Path}.attributes.care_instructions", slug, "care_instructions must be Hebrew and at most 200 characters.");
    }

    private void ValidateBusinessText(ProductView p, CatalogState state)
    {
        var f = p.File;
        var slug = p.Slug;
        var brand = p.Text("brand");
        if (brand is not null && _rules.Brands.TryGetValue(brand, out var b))
        {
            if (!b.Leaves.Contains(p.Leaf) || !b.Audiences.Contains(p.AudienceCode))
            {
                Add("B-06", Severity.Warning, f, p.Path, slug, "Outside the brand's usual specialization (leaf or audience).", $"{string.Join("|", b.Leaves)} / {string.Join("|", b.Audiences)}", $"{p.Leaf} / {p.AudienceCode}");
                state.OutsideBrandSpecialization.Add(slug);
            }
            if (!slug.StartsWith(brand.Replace('_', '-') + "-", StringComparison.Ordinal))
                Add("B-17", Severity.Error, f, p.Path + ".slug", slug, "Slug must start with the brand code (with hyphens).", brand.Replace('_', '-') + "-…", slug);
            if (p.Data.NameHe.Contains(b.LabelHe, StringComparison.Ordinal) || p.Data.NameHe.Contains(brand, StringComparison.Ordinal))
                Add("B-19", Severity.Warning, f, p.Path + ".nameHe", slug, "Brand name appears in nameHe.");
        }
        if (p.Bool("waterproof") == true && p.Bool("water_resistant") == false)
            Add("B-08", Severity.Error, f, p.Path + ".attributes", slug, "waterproof: true requires water_resistant to be absent or true.");
        if (p.Attrs.ContainsKey("max_laptop_inches") != (p.Bool("laptop_compartment") == true))
            Add("B-09", Severity.Error, f, p.Path + ".attributes", slug, "max_laptop_inches must be present exactly when laptop_compartment is true.");
        if (p.Number("heel_height_cm") is { } heel &&
            (p.Leaf == "heels" && heel < 4 || p.Leaf == "flats" && heel > 1.5m || _reg.Subtree("sneakers").Contains(p.Leaf) && heel > 5))
            Add("B-10", Severity.Warning, f, p.Path + ".attributes.heel_height_cm", slug, "Heel height is implausible for the leaf.", null, $"{p.Leaf} {heel.ToString(CultureInfo.InvariantCulture)}");

        var text = p.Data.NameHe + " " + p.Data.DescriptionHe;
        foreach (var phrase in HebrewText.CommercialWording(text).Distinct())
            Add("B-11", Severity.Error, f, p.Path, slug, "Price, discount, stock or SKU wording in nameHe/descriptionHe.", null, phrase);
        foreach (var color in ColorWords())
            if (HebrewText.Word(color).IsMatch(text))
            {
                Add("B-12", Severity.Warning, f, p.Path, slug, "Color name in nameHe/descriptionHe (color filters would be bypassed).", null, color);
                break;
            }
        if (p.List("intended_use").Contains("school") && !p.IsKid)
            Add("B-15", Severity.Warning, f, p.Path + ".attributes.intended_use", slug, "intended_use school with an adult audience.");
        var length = HebrewText.Normalize(p.Data.DescriptionHe).Length;
        if (length is < 150 or > 600)
            Add("B-16", Severity.Warning, f, p.Path + ".descriptionHe", slug, "descriptionHe should be 150-600 characters.", "150-600", length.ToString(CultureInfo.InvariantCulture));
        if (HebrewText.AgeAsFact(text) is { Success: true } age)
            Add("B-23", Severity.Warning, f, p.Path, slug, "Age stated as a fact (sizes are heights; age is an estimate).", null, age.Value);
        if (HebrewText.HalachicWording(text) is { } halachic)
            Add("B-24", Severity.Error, f, p.Path, slug, "Halachic wording is not allowed (modest is not a halachic ruling).", null, halachic);

        // B-20 scale plausibility (§6.2)
        var season = p.List("season");
        if (p.Text("fabric_weight") == "heavy" && season.SequenceEqual(["summer"])) Add("B-20", Severity.Warning, f, p.Path, slug, "Heavy fabric for summer only.");
        if (p.Text("warmth_level") == "very_warm" && season.Contains("summer")) Add("B-20", Severity.Warning, f, p.Path, slug, "very_warm in summer.");
        if (p.Text("warmth_level") == "light" && p.Leaf == "coats") Add("B-20", Severity.Warning, f, p.Path, slug, "Light warmth level on a coat.");
        if (p.Text("cushioning") == "minimal" && p.Leaf == "running-shoes") Add("B-20", Severity.Warning, f, p.Path, slug, "Minimal cushioning on a running shoe.");
        if (p.Text("outsole_grip") == "trail" && p.Leaf is not ("hiking-boots" or "running-shoes" or "sandals"))
            Add("B-20", Severity.Warning, f, p.Path, slug, "Trail grip outside hiking boots, running shoes and sandals.", null, p.Leaf);

        // B-07 modest (§6.3)
        var style = p.List("style");
        p.ModestFailures = ModestLeaves.Contains(p.Leaf) ? ModestFailures(p) : null;
        if (style.Contains("modest"))
        {
            state.Modest.Add(p.Slug);
            if (!ModestLeaves.Contains(p.Leaf) || !p.Audience.All(a => a is "women" or "girls"))
                Add("B-07", Severity.Error, f, p.Path + ".attributes.style", slug, "modest is not allowed for this leaf or audience.", null, $"{p.Leaf} / {string.Join(",", p.Audience)}");
            else if (p.ModestFailures!.Count > 0)
                Add("B-07", Severity.Error, f, p.Path + ".attributes.style", slug, "modest conditions are not met.", null, string.Join(",", p.ModestFailures));
        }
        else if (p.ModestFailures is { Count: 0 } && p.Leaf is "dresses" or "skirts" && style.Intersect(["classic", "elegant"]).Any()
                 && p.Audience.All(a => a is "women" or "girls"))
            Add("B-07", Severity.Warning, f, p.Path + ".attributes.style", slug, "Meets every modest condition but is not tagged modest.");
    }

    private static List<string> ModestFailures(ProductView p)
    {
        var fails = new List<string>();
        if (SleevedModestLeaves.Contains(p.Leaf))
        {
            if (p.Text("sleeve_length") is not ("elbow" or "three_quarter" or "long")) fails.Add("sleeve_length");
            if (p.Text("neckline") is not ("crew" or "high" or "collared")) fails.Add("neckline");
        }
        if (p.Leaf is "dresses" or "skirts" && p.Text("garment_length") is not ("midi" or "maxi")) fails.Add("garment_length");
        if (p.Bool("sheer") != false) fails.Add("sheer");
        if (p.Text("fit") is null or "slim") fails.Add("fit");
        return fails;
    }

    private IEnumerable<string> ColorWords() =>
        _reg.Colors.Values.Select(c => c.NameHe)
            .Concat(["לבנה", "לבנות", "שחורה", "שחורות", "אדומה", "כחולה", "ירוקה", "צהובה", "סגולה", "ורודה", "אפורה", "חומה"])
            .Distinct().OrderByDescending(s => s.Length);

    private string Department(ProductView p) => p.Root switch
    {
        "clothing" => p.AudienceCode switch { "W" => "W", "M" => "M", "U" => "U", "G" or "B" => "K", _ => "?" },
        "footwear" => "F",
        "bags" => "B",
        "accessories" => "A",
        _ => "?",
    };

    private static readonly Dictionary<string, string[]> SystemsByAudience = new()
    {
        ["W"] = ["clothing_alpha", "clothing_eu", "footwear_eu"],
        ["M"] = ["clothing_alpha", "footwear_eu"],
        ["U"] = ["clothing_alpha", "footwear_eu"],
        ["G"] = ["kids_eu", "footwear_eu"],
        ["B"] = ["kids_eu", "footwear_eu"],
    };

    private static readonly Dictionary<string, (int Min, int Max)> FootwearByAudience = new()
    {
        ["W"] = (35, 42), ["M"] = (39, 46), ["U"] = (36, 46), ["G"] = (20, 39), ["B"] = (20, 39),
    };

    private void ValidateVariants(ProductView p, CatalogState state)
    {
        var f = p.File;
        var slug = p.Slug;
        var vs = p.Variants;
        if (vs.Count == 0) { Add("V-01", Severity.Error, f, p.Path + ".variants", slug, "A product needs at least one variant."); return; }
        if (p.Data.IsActive && !vs.Any(v => v.IsActive)) Add("V-01", Severity.Error, f, p.Path + ".variants", slug, "An active product needs an active variant.");
        if (vs.Any(v => v.ColorCode is null)) Add("B-13", Severity.Error, f, p.Path + ".variants", slug, "Every variant needs a color in the demo catalog.");
        if (vs.Select(v => v.SizeSystem is not null).Distinct().Count() > 1) Add("V-02", Severity.Error, f, p.Path + ".variants", slug, "Either every variant has a size or none has.");
        var systems = vs.Select(v => v.SizeSystem).OfType<string>().Distinct().ToList();
        if (systems.Count > 1) Add("V-03", Severity.Error, f, p.Path + ".variants", slug, "Only one size system per product.", null, string.Join(",", systems));
        foreach (var s in systems.Where(s => !_reg.AllowedSizeSystems(p.Leaf).Contains(s)))
            Add("V-03", Severity.Error, f, p.Path + ".variants", slug, "Size system is not allowed on the primary category chain.", null, $"{s} on {p.Leaf}");

        var ac = p.AudienceCode;
        if (systems.Count > 0)
        {
            var system = systems[0];
            if (ac is "K" or "MIXED") Add("B-04", Severity.Error, f, p.Path + ".attributes.target_audience", slug, "Adults with kids, or girls+boys, only on unsized products.", null, string.Join(",", p.Audience));
            if (SystemsByAudience.TryGetValue(ac, out var allowed) && !allowed.Contains(system))
                Add("B-03", Severity.Error, f, p.Path + ".variants", slug, "Audience and size system do not match.", string.Join("|", allowed), $"{ac}/{system}");
            if (system == "clothing_eu" && (ac != "W" || p.Leaf is not ("jeans" or "trousers" or "skirts" or "dresses")))
                Add("B-05", Severity.Error, f, p.Path + ".variants", slug, "clothing_eu only for women's jeans, trousers, skirts and dresses.");
            if (system == "footwear_eu" && FootwearByAudience.TryGetValue(ac, out var range))
                foreach (var (v, j) in vs.Select((v, j) => (v, j)))
                    if (int.TryParse(v.SizeLabel, NumberStyles.None, CultureInfo.InvariantCulture, out var size) && (size < range.Min || size > range.Max))
                        Add("B-03", Severity.Error, f, $"{p.Path}.variants[{j}].sizeLabel", slug, "Footwear size outside the audience range.", $"{range.Min}-{range.Max}", $"{ac} {size}");
        }

        // V-04 / B-18 / U-09: the expected SKU is BUILT from the product, never parsed (contract §11.2)
        var first = vs[0];
        var parts = first.Sku.Split('-');
        var model = string.Join('-', parts.Take(3));
        var department = Department(p);
        var leafCode = _rules.LeafCodes.GetValueOrDefault(p.Leaf);
        if (parts.Length < 3 || parts[0].Length != 1 || parts[1].Length != 3 || parts[2].Length != 4 || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            Add("V-04", Severity.Error, f, p.Path + ".variants[0].sku", slug, "Cannot read the model code D-TTT-NNNN.", null, first.Sku);
        else
        {
            if (parts[0] != department) Add("B-18", Severity.Error, f, p.Path + ".variants[0].sku", slug, "D does not match the root and audience.", department, parts[0]);
            if (parts[1] != leafCode) Add("V-04", Severity.Error, f, p.Path + ".variants[0].sku", slug, "TTT does not match the primary leaf.", leafCode, parts[1]);
            var key = (parts[0], parts[1]);
            if (!state.ModelNumbers.TryGetValue(key, out var numbers)) state.ModelNumbers[key] = numbers = [];
            numbers.Add(number);
        }
        if (!state.Models.TryAdd(model, slug)) Add("U-09", Severity.Error, f, p.Path + ".variants", slug, "Model code is used by another product.", null, model);

        var combos = new HashSet<(string?, string?, string?)>();
        var brand = p.Text("brand");
        foreach (var (v, j) in vs.Select((v, j) => (v, j)))
        {
            var vp = $"{p.Path}.variants[{j}]";
            if (!combos.Add((v.ColorCode, v.SizeSystem, v.SizeLabel))) Add("U-10", Severity.Error, f, vp, slug, "Duplicate color/size in the product.");
            if (!state.Skus.TryAdd(v.Sku, slug)) Add("U-07", Severity.Error, f, vp + ".sku", slug, "Duplicate SKU in the catalog.", null, v.Sku);
            if (v.ColorCode is not null && !_reg.Colors.ContainsKey(v.ColorCode)) { Add("R-05", Severity.Error, f, vp + ".colorCode", slug, "Unknown color.", null, v.ColorCode); continue; }
            if (v.SizeSystem is not null && !(_reg.SizeOrder.TryGetValue(v.SizeSystem, out var labels) && labels.Contains(v.SizeLabel ?? "")))
                Add("R-06", Severity.Error, f, vp, slug, "Unknown size.", null, $"{v.SizeSystem}/{v.SizeLabel}");
            var expected = model + (v.ColorCode is null ? "" : "-" + _rules.ColorSkuAbbr.GetValueOrDefault(v.ColorCode)) + (v.SizeLabel is null ? "" : "-" + v.SizeLabel);
            if (v.Sku != expected) Add("V-04", Severity.Error, f, vp + ".sku", slug, "SKU does not match the convention.", expected, v.Sku);

            foreach (var (field, amount) in new[] { ("price", (decimal?)v.Price), ("salePrice", v.SalePrice) })
            {
                if (amount is not { } x) continue;
                if (x.Scale > 2) Add("S-06", Severity.Error, f, $"{vp}.{field}", slug, $"{field} has more than 2 decimals.", null, x.ToString(CultureInfo.InvariantCulture));
                if (x <= 0 || x > 9_999_999_999.99m) Add("V-05", Severity.Error, f, $"{vp}.{field}", slug, $"{field} is outside the money range.", null, x.ToString(CultureInfo.InvariantCulture));
                if (x * 100 % 100 is not (90 or 0)) Add("V-08", Severity.Warning, f, $"{vp}.{field}", slug, $"{field} does not end in .90 or .00.", null, x.ToString(CultureInfo.InvariantCulture));
            }
            if (v.SalePrice is { } sale)
            {
                if (sale >= v.Price) Add("V-06", Severity.Error, f, vp + ".salePrice", slug, "salePrice must be strictly below price.");
                else
                {
                    var discount = (v.Price - sale) / v.Price;
                    if (discount > 0.70m) Add("V-07", Severity.Error, f, vp + ".salePrice", slug, "Discount above 70%.", "<=70%", discount.ToString("P1", CultureInfo.InvariantCulture));
                    else if (Math.Round(discount, 3) is < 0.10m or > 0.50m)
                        Add("V-07", Severity.Warning, f, vp + ".salePrice", slug, "Discount outside 10%-50%.", "10%-50%", discount.ToString("P1", CultureInfo.InvariantCulture));
                }
            }
            if (v.StockQuantity > 1000) Add("V-11", Severity.Error, f, vp + ".stockQuantity", slug, "Stock above 1000.");
            else if (v.StockQuantity > 200) Add("V-11", Severity.Warning, f, vp + ".stockQuantity", slug, "Stock above 200.");

            if (_rules.Prices.TryGetValue(p.Leaf, out var prices))
            {
                var band = p.IsKid ? prices.Kids : prices.Adult;
                if (band is null) Add("V-08", Severity.Error, f, vp + ".price", slug, "The leaf has no price range for this audience group.", null, p.IsKid ? "kids" : "adult");
                else
                {
                    decimal lo = decimal.Parse(band[0], CultureInfo.InvariantCulture), hi = decimal.Parse(band[1], CultureInfo.InvariantCulture);
                    if (v.Price < lo || v.Price > hi)
                        Add("V-08", Severity.Error, f, vp + ".price", slug, "Price outside the leaf range.", $"{band[0]}-{band[1]}", v.Price.ToString(CultureInfo.InvariantCulture));
                    else if (brand is not null && _rules.Brands.TryGetValue(brand, out var b) && _rules.TierBandsPercent.TryGetValue(b.Tier, out var pct))
                    {
                        var bandLo = lo + (hi - lo) * pct[0] / 100m;
                        var bandHi = lo + (hi - lo) * pct[1] / 100m;
                        if (v.Price < bandLo || v.Price > bandHi)
                            Add("V-08", Severity.Warning, f, vp + ".price", slug, $"Price outside the {b.Tier} tier band.", $"{bandLo:0.00}-{bandHi:0.00}", v.Price.ToString(CultureInfo.InvariantCulture));
                    }
                }
            }
        }
        if (vs.Count > 40) Add("V-12", Severity.Warning, f, p.Path + ".variants", slug, "More than 40 variants.", "<=40", vs.Count.ToString(CultureInfo.InvariantCulture));
        var regular = vs.Select(v => v.Price).ToList();
        if (regular.Min() > 0 && (regular.Max() - regular.Min()) / regular.Min() > 0.25m)
            Add("V-09", Severity.Warning, f, p.Path + ".variants", slug, "Regular price spread above 25%.");
        foreach (var g in vs.GroupBy(v => v.ColorCode).Where(g => g.Select(v => v.SalePrice).Distinct().Count() > 1))
            Add("V-10", Severity.Warning, f, p.Path + ".variants", slug, "Sale price differs within one color.", null, g.Key);
        if (systems.Count == 1 && _reg.SizeOrder.TryGetValue(systems[0], out var order))
        {
            var idx = vs.Select(v => order.IndexOf(v.SizeLabel ?? "")).Where(i => i >= 0).Distinct().Order().ToList();
            if (idx.Count > 0 && idx[^1] - idx[0] + 1 != idx.Count)
                Add("V-14", Severity.Warning, f, p.Path + ".variants", slug, "Gap in the size run.", null, string.Join(",", idx.Select(i => order[i])));
        }
    }

    private string View(ProductView p) => p.Root switch
    {
        "clothing" => "front",
        "footwear" => "three_quarter",
        "bags" => "front",
        _ => p.Leaf switch { "wallets" or "sunglasses" => "front", "scarves" or "belts" or "gloves" => "top", "hats" => "three_quarter", _ => "?" },
    };

    private void ValidateImages(ProductView p, CatalogState state)
    {
        var f = p.File;
        var slug = p.Slug;
        if (p.Images.Count != 1) Add("I-01", Severity.Error, f, p.Path + ".images", slug, "A products file has exactly one image per product (the primary).", "1", p.Images.Count.ToString(CultureInfo.InvariantCulture));
        var colors = p.Variants.Select(v => v.ColorCode).ToHashSet();
        foreach (var (im, k) in p.Images.Select((im, k) => (im, k)))
        {
            var ip = $"{p.Path}.images[{k}]";
            if (k == 0 && (!im.IsPrimary || im.DisplayOrder != 0)) Add("I-01", Severity.Error, f, ip, slug, "The image must be primary with displayOrder 0.");
            if (!colors.Contains(im.ColorCode)) Add("I-02", Severity.Error, f, ip + ".colorCode", slug, "Image color is not one of the product's variant colors.", null, im.ColorCode);
            if (k == 0 && p.Variants.Count > 0 && im.ColorCode != p.Variants[0].ColorCode)
                Add("V-13", Severity.Error, f, ip + ".colorCode", slug, "Primary image color must be the first variant's color.", p.Variants[0].ColorCode, im.ColorCode);
            var expected = $"catalog/products/{slug}/{im.DisplayOrder:00}-{View(p)}-{im.ColorCode ?? "general"}.webp";
            if (im.StorageKey != expected) Add("I-03", Severity.Error, f, ip + ".storageKey", slug, "storageKey does not match the convention.", expected, im.StorageKey);
            if (!state.StorageKeys.TryAdd(im.StorageKey, slug)) Add("U-08", Severity.Error, f, ip + ".storageKey", slug, "Duplicate storageKey.", null, im.StorageKey);
            var alt = HebrewText.Normalize(im.AltText);
            if (alt.Length is < 1 or > 200 || !HebrewText.ContainsHebrew(alt)) Add("I-04", Severity.Error, f, ip + ".altText", slug, "altText must be Hebrew, 1-200 characters.");
            if (im.ColorCode is not null && _reg.Colors.TryGetValue(im.ColorCode, out var color) && !im.AltText.Contains(color.NameHe, StringComparison.Ordinal))
                Add("I-05", Severity.Warning, f, ip + ".altText", slug, "altText does not mention the color name.", color.NameHe, im.AltText);
        }
    }

    /// <summary>
    /// I-06/I-07: images must exist and be approved before import. No image has been generated yet (no images
    /// manifest), so every image is pending. --allow-pending-images (approved for the local demo database only)
    /// downgrades this to one warning; without it the import is blocked.
    /// </summary>
    private void ValidateImagesPipeline(List<ProductView> products, Options options)
    {
        var images = products.Sum(p => p.Images.Count);
        if (images == 0) return;
        Add("I-07", options.AllowPendingImages ? Severity.Warning : Severity.Error, "catalog", null, "images",
            options.AllowPendingImages
                ? "Images are pending (no images manifest yet); allowed by --allow-pending-images. The import stores storage keys only."
                : "Images are not generated/approved yet (no images manifest). Use --allow-pending-images only for the local demo database.",
            "approved", $"{images} pending");
    }

    private void ValidateAcrossProducts(List<ProductView> products, CatalogState state)
    {
        foreach (var (name, slugs) in state.Names.Where(n => n.Value.Count > 1))
            Add("U-13", Severity.Warning, "catalog", null, string.Join(",", slugs), "Duplicate nameHe.", null, name);
        foreach (var ((d, t), numbers) in state.ModelNumbers)
        {
            var sorted = numbers.Order().ToList();
            if (!sorted.SequenceEqual(Enumerable.Range(1, sorted.Count)))
                Add("U-09", Severity.Warning, "catalog", null, $"{d}-{t}", "Model numbers are not contiguous from 0001.", $"1..{sorted.Count}", string.Join(",", sorted));
        }
        _ = products;
    }
}

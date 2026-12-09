using System.Globalization;
using System.Text.RegularExpressions;
using Shopping.Application.Catalog.Import;

namespace Shopping.CatalogTool.Validation;

// Whole-catalog rules: statistics, distribution and coverage (C rules, contract §4 and §15.2),
// and the coverage claims F01-F26 that the assistant's scenarios rely on (contract §17, rule C-09).
internal sealed partial class CatalogValidator
{
    private static readonly string[] AudienceCodes = ["W", "M", "U", "G", "B", "K"];

    private bool Available(ProductView p, VariantImport v) =>
        p.Data.IsActive && v.IsActive && v.StockQuantity > 0 && _reg.Categories.ContainsKey(p.Leaf) && _reg.Visible(p.Leaf);

    private static decimal Effective(VariantImport v) => v.SalePrice ?? v.Price;

    private Dictionary<string, object> Statistics(List<ProductView> products, CatalogState state)
    {
        var all = products.SelectMany(p => p.Variants.Select(v => (p, v))).ToList();
        var active = all.Where(x => x.v.IsActive).ToList();
        var collections = products.Count(p => p.Additional.Any(_collections.Contains));
        return new Dictionary<string, object>
        {
            ["products"] = products.Count,
            ["variants"] = all.Count,
            ["images"] = products.Sum(p => p.Images.Count),
            ["productsByLeaf"] = products.GroupBy(p => p.Leaf).OrderBy(g => g.Key, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.GroupBy(p => p.AudienceCode).OrderBy(x => x.Key, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Count())),
            ["productsByBrand"] = products.GroupBy(p => p.Text("brand") ?? "?").OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count()),
            ["unisexAdults"] = products.Count(p => p.AudienceCode == "U"),
            ["unisexKids"] = products.Count(p => p.AudienceCode == "K"),
            ["activeSkus"] = active.Count,
            ["activeSkusOutOfStock"] = active.Count(x => x.v.StockQuantity == 0),
            ["outOfStockSkuRatio"] = active.Count == 0 ? 0 : Math.Round((double)active.Count(x => x.v.StockQuantity == 0) / active.Count, 4),
            ["inactiveProducts"] = products.Count(p => !p.Data.IsActive),
            ["activeProductsAllOutOfStock"] = products.Count(p => p.Data.IsActive && p.Variants.All(v => v.StockQuantity == 0)),
            ["productsOnSale"] = products.Count(p => p.Variants.Any(v => v.SalePrice is not null)),
            ["productsInACollection"] = collections,
            ["productsInTwoCollections"] = products.Count(p => p.Additional.Count(_collections.Contains) >= 2),
            ["productsWithAdditionalLeaf"] = products.Count(p => p.Additional.Any(_rules.LeafCodes.ContainsKey)),
            ["collectionMembership"] = products.SelectMany(p => p.Additional).GroupBy(s => s).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count()),
            ["modest"] = state.Modest.Count,
            ["productsWithThreeColors"] = products.Count(p => p.ColorCodes.Count >= 3),
            ["outsideBrandSpecialization"] = state.OutsideBrandSpecialization.Count,
        };
    }

    private void ValidateDistribution(List<ProductView> products, CatalogState state, Dictionary<string, object> stats, Mode mode)
    {
        const string F = "catalog";
        var final = mode == Mode.Final;
        var byLeaf = products.GroupBy(p => p.Leaf).ToDictionary(g => g.Key, g => g.GroupBy(p => p.AudienceCode).ToDictionary(x => x.Key, x => x.Count()));

        // C-01 per (leaf, audience): exact in --final, a ceiling in --batch
        foreach (var (leaf, target) in _rules.Distribution)
        {
            var got = byLeaf.GetValueOrDefault(leaf) ?? [];
            foreach (var code in AudienceCodes)
            {
                int want = target.GetValueOrDefault(code), have = got.GetValueOrDefault(code);
                if (final ? have != want : have > want)
                    Add("C-01", Severity.Error, F, null, $"{leaf}/{code}", final ? "Product count differs from the distribution." : "Product count exceeds the distribution.",
                        want.ToString(CultureInfo.InvariantCulture), have.ToString(CultureInfo.InvariantCulture));
            }
            foreach (var code in got.Keys.Where(c => !AudienceCodes.Contains(c)))
                Add("C-01", Severity.Error, F, null, $"{leaf}/{code}", "Audience combination outside the distribution.", null, got[code].ToString(CultureInfo.InvariantCulture));
        }
        foreach (var leaf in byLeaf.Keys.Where(l => !_rules.Distribution.ContainsKey(l)))
            Add("C-01", Severity.Error, F, null, leaf, "Primary leaf is not in the distribution.");

        var total = _rules.Distribution.Values.Sum(d => d.Values.Sum());
        int unisexTarget = _rules.Distribution.Values.Sum(d => d.GetValueOrDefault("U")), kidsTarget = _rules.Distribution.Values.Sum(d => d.GetValueOrDefault("K"));
        int u = (int)stats["unisexAdults"], k = (int)stats["unisexKids"], inactive = (int)stats["inactiveProducts"], allOut = (int)stats["activeProductsAllOutOfStock"];
        if (final ? products.Count != total : products.Count > total)
            Add("C-01", Severity.Error, F, null, "catalog", "Total product count.", total.ToString(CultureInfo.InvariantCulture), products.Count.ToString(CultureInfo.InvariantCulture));
        if (final ? u != unisexTarget || k != kidsTarget : u > unisexTarget || k > kidsTarget)
            Add("C-02", Severity.Error, F, null, "catalog", "Unisex counts (adults U / kids K).", $"{unisexTarget}/{kidsTarget}", $"{u}/{k}");
        if (final ? inactive != 9 : inactive > 9) // §4.4
            Add("C-06", Severity.Error, F, null, "catalog", "Inactive products.", "9", inactive.ToString(CultureInfo.InvariantCulture));
        if (final ? allOut != 9 : allOut > 9) // §4.4
            Add("C-07", Severity.Error, F, null, "catalog", "Active products whose SKUs are all out of stock.", "9", allOut.ToString(CultureInfo.InvariantCulture));
        if (!final) return;

        var byBrand = (Dictionary<string, int>)stats["productsByBrand"];
        foreach (var (code, brand) in _rules.Brands)
        {
            var n = byBrand.GetValueOrDefault(code);
            if (n < 8) Add("C-03", Severity.Error, F, null, code, "Brand has fewer than 8 products.", ">=8", n.ToString(CultureInfo.InvariantCulture));
            else if (n < brand.TargetProducts[0] || n > brand.TargetProducts[1])
                Add("C-03", Severity.Warning, F, null, code, "Brand outside its target range.", $"{brand.TargetProducts[0]}-{brand.TargetProducts[1]}", n.ToString(CultureInfo.InvariantCulture));
        }
        var ratio = (double)stats["outOfStockSkuRatio"];
        if (ratio is < 0.12 or > 0.15) Add("C-04", Severity.Warning, F, null, "catalog", "Active SKUs with zero stock should be 12%-15%.", "0.12-0.15", ratio.ToString(CultureInfo.InvariantCulture));
        var onSale = (int)stats["productsOnSale"];
        if (onSale is < 54 or > 66) Add("C-05", Severity.Warning, F, null, "catalog", "Products on sale should be 54-66.", "54-66", onSale.ToString(CultureInfo.InvariantCulture));

        var membership = (Dictionary<string, int>)stats["collectionMembership"];
        foreach (var (slug, minimum) in _rules.CollectionTargets.MinimumPerCollection)
            if (membership.GetValueOrDefault(slug) < minimum)
                Add("C-08", Severity.Error, F, null, slug, "Collection below its minimum.", $">={minimum}", membership.GetValueOrDefault(slug).ToString(CultureInfo.InvariantCulture));
        int inOne = (int)stats["productsInACollection"], inTwo = (int)stats["productsInTwoCollections"];
        var range = _rules.CollectionTargets.ProductsInAtLeastOne;
        if (inOne < range[0] || inOne > range[1]) Add("C-08", Severity.Error, F, null, "catalog", "Products in at least one collection.", $"{range[0]}-{range[1]}", inOne.ToString(CultureInfo.InvariantCulture));
        if (inTwo < _rules.CollectionTargets.ProductsInAtLeastTwo)
            Add("C-08", Severity.Error, F, null, "catalog", "Products in at least two collections.", $">={_rules.CollectionTargets.ProductsInAtLeastTwo}", inTwo.ToString(CultureInfo.InvariantCulture));

        var variants = (int)stats["variants"];
        if (variants is < 1800 or > 2100) Add("C-10", Severity.Warning, F, null, "catalog", "Total SKUs should be 1,800-2,100.", "1800-2100", variants.ToString(CultureInfo.InvariantCulture));
        if (state.Modest.Count < 25) Add("C-11", Severity.Warning, F, null, "catalog", "At least 25 modest products.", ">=25", state.Modest.Count.ToString(CultureInfo.InvariantCulture));
        var threeColors = (int)stats["productsWithThreeColors"];
        if (threeColors < 10) Add("C-12", Severity.Error, F, null, "catalog", "At least 10 products with 3+ colors.", ">=10", threeColors.ToString(CultureInfo.InvariantCulture));
        var withLeaf = (int)stats["productsWithAdditionalLeaf"];
        if (withLeaf is < 10 or > 25) Add("C-13", Severity.Warning, F, null, "catalog", "10-25 products with an additional product category.", "10-25", withLeaf.ToString(CultureInfo.InvariantCulture));
        if (state.OutsideBrandSpecialization.Count > 15)
            Add("C-14", Severity.Warning, F, null, "catalog", "At most 15 products outside their brand specialization.", "<=15", state.OutsideBrandSpecialization.Count.ToString(CultureInfo.InvariantCulture));
    }

    // =========================================================================================== F01-F26
    private Dictionary<string, CoverageResult> Coverage(List<ProductView> products)
    {
        var result = new Dictionary<string, CoverageResult>(StringComparer.Ordinal);
        void Claim(string id, bool ok, string detail) => result[id] = new CoverageResult(ok, detail);
        static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

        bool Under(ProductView p, string node)
        {
            var sub = _reg.Subtree(node);
            return sub.Contains(p.Leaf) || p.Additional.Any(sub.Contains);
        }
        List<VariantImport> Avail(ProductView p, string? color = null, string? size = null, string? system = null, decimal? maxEffective = null) =>
            p.Variants.Where(v => Available(p, v) && (color is null || v.ColorCode == color) && (size is null || v.SizeLabel == size)
                                  && (system is null || v.SizeSystem == system) && (maxEffective is null || Effective(v) <= maxEffective)).ToList();
        bool Women(ProductView p) => p.Audience.Contains("women");
        bool ZeroWhite38(VariantImport v) => v.ColorCode == "white" && v.SizeLabel == "38" && v.StockQuantity == 0;
        const decimal T300 = 300m;

        var f01 = products.Where(p => Under(p, "sneakers") && Women(p) && Avail(p, "white", "38", "footwear_eu", T300).Count > 0).ToList();
        var f01Sale = f01.Count(p => Avail(p, "white", "38", "footwear_eu", T300).Any(v => v.SalePrice is not null && v.Price > T300));
        var f01Exact = f01.Count(p => Avail(p, "white", "38", "footwear_eu", T300).Any(v => Effective(v) == T300));
        Claim("F01", f01.Count >= 3 && f01Sale > 0 && f01Exact > 0, $"products={N(f01.Count)} onlyBySale={N(f01Sale)} exactly300={N(f01Exact)}");

        var f02 = products.Where(p => Under(p, "sneakers") && p.Audience.SequenceEqual(["girls"]) && Avail(p, size: "38", system: "footwear_eu", maxEffective: T300).Count > 0).ToList();
        var f02NoWhite = f02.Count(p => !p.ColorCodes.Contains("white"));
        Claim("F02", f02.Count >= 3 && f02NoWhite >= 2, $"products={N(f02.Count)} withoutWhite={N(f02NoWhite)}");

        Claim("F03", products.All(p => p.Text("brand") is { } b && _rules.Brands.ContainsKey(b)), "every product has a known brand");

        var strideLab = products.Where(p => p.Text("brand") == "stride_lab").ToList();
        int f04a = strideLab.Count(p => Avail(p, "white", "38", "footwear_eu").Count > 0), f04b = strideLab.Count(p => p.Variants.Any(ZeroWhite38));
        Claim("F04", f04a >= 5 && f04b >= 1, $"available={N(f04a)} white38Zero={N(f04b)}");

        var f05 = products.Count(p => Avail(p, "white", "40").Count > 0 && Avail(p, "black", "38").Count > 0 && p.Variants.Any(ZeroWhite38));
        Claim("F05", f05 >= 1, $"products={N(f05)}");

        var womenFootwear = products.Where(p => p.Root == "footwear" && Women(p)).ToList();
        var effectives = womenFootwear.SelectMany(p => Avail(p, "white", "38", "footwear_eu")).Select(Effective).ToHashSet();
        Claim("F06", new[] { 300.01m, 300.00m, 299.90m }.All(effectives.Contains),
            "found=" + string.Join(",", effectives.Where(x => x is >= 299 and <= 301).Order().Select(x => x.ToString(CultureInfo.InvariantCulture))));

        var oneColorSale = products.Count(p => p.Variants.Where(v => v.SalePrice is not null).Select(v => v.ColorCode).Distinct().Count() is var n && n > 0 && n < p.ColorCodes.Count);
        var below300 = products.Count(p => p.Variants.Any(v => v.SalePrice is { } s && v.Price > T300 && s <= T300));
        var saleOutOfStock = products.Sum(p => p.Variants.Count(v => v.SalePrice is not null && v.StockQuantity == 0));
        Claim("F07", oneColorSale > 0 && below300 > 0 && saleOutOfStock > 0, $"oneColorSale={N(oneColorSale)} below300BySale={N(below300)} saleOnOutOfStock={N(saleOutOfStock)}");

        var offWhiteCream = new[] { "off_white", "cream" }.All(c => womenFootwear.Any(p => Avail(p, c, "38", "footwear_eu").Count > 0));
        var blueCodesPerLeaf = products.SelectMany(p => p.Variants.Where(v => v.ColorCode is not null && _reg.Colors.TryGetValue(v.ColorCode, out var c) && c.ColorFamily == "blue")
                .Select(v => (p.Leaf, v.ColorCode))).Distinct().GroupBy(x => x.Leaf).Select(g => g.Count()).DefaultIfEmpty(0).Max();
        Claim("F08", offWhiteCream && blueCodesPerLeaf >= 3, $"offWhiteAndCream38={offWhiteCream} maxBlueCodesInOneLeaf={N(blueCodesPerLeaf)}");

        Claim("F09", new[] { "casual-sneakers", "running-shoes", "training-shoes" }.All(l => products.Any(p => p.Leaf == l && Avail(p).Count > 0)), "each sneaker leaf has an available product");

        int inCollection = products.Count(p => p.Additional.Any(_collections.Contains)), inTwo = products.Count(p => p.Additional.Count(_collections.Contains) >= 2),
            withLeaf = products.Count(p => p.Additional.Any(_rules.LeafCodes.ContainsKey));
        Claim("F10", inCollection >= 45 && inTwo >= 5 && withLeaf >= 10, $"inCollection={N(inCollection)} inTwo={N(inTwo)} withAdditionalLeaf={N(withLeaf)}");
        var lastSeason = products.Count(p => p.Additional.Contains("last-season"));
        Claim("F11", lastSeason >= 8, $"lastSeason={N(lastSeason)}");

        var f12 = new Dictionary<string, int>();
        var f13 = new Dictionary<string, (int Waterproof, int ResistantOnly, int BothFalse)>();
        foreach (var domain in new[] { "outerwear", "footwear", "bags" })
        {
            var sub = _reg.Subtree(domain);
            var ps = products.Where(p => sub.Contains(p.Leaf)).ToList();
            f12[domain] = ps.GroupBy(p => p.Leaf).Select(g => Math.Min(g.Count(p => p.Bool("waterproof") == false), g.Count(p => !p.Attrs.ContainsKey("waterproof")))).DefaultIfEmpty(0).Max();
            f13[domain] = (ps.Count(p => p.Bool("waterproof") == true), ps.Count(p => p.Bool("water_resistant") == true && p.Bool("waterproof") != true),
                ps.Count(p => p.Bool("waterproof") == false && p.Bool("water_resistant") == false));
        }
        Claim("F12", f12.Values.All(v => v >= 2), string.Join(" ", f12.Select(x => $"{x.Key}={N(x.Value)}")));
        Claim("F13", f13.Values.All(v => Math.Min(v.Waterproof, Math.Min(v.ResistantOnly, v.BothFalse)) >= 3),
            string.Join(" ", f13.Select(x => $"{x.Key}={N(x.Value.Waterproof)}/{N(x.Value.ResistantOnly)}/{N(x.Value.BothFalse)}")));

        var hoodSubtree = _reg.Subtree("sweatshirts").Concat(_reg.Subtree("outerwear")).ToHashSet();
        int heel0 = products.Count(p => p.Root == "footwear" && p.Number("heel_height_cm") == 0), nonLeather = womenFootwear.Count(p => p.Text("material") != "leather"),
            hoodFalse = products.Count(p => hoodSubtree.Contains(p.Leaf) && p.Bool("hood") == false);
        Claim("F14", heel0 >= 5 && nonLeather >= 5 && hoodFalse >= 3, $"heel0={N(heel0)} womenNonLeather={N(nonLeather)} hoodFalse={N(hoodFalse)}");

        var pairs = 0;
        foreach (var leaf in _rules.LeafCodes.Keys)
        {
            var lp = products.Where(p => p.Leaf == leaf).ToList();
            for (var i = 0; i < lp.Count; i++)
                for (var j = i + 1; j < lp.Count; j++)
                {
                    var diff = lp[i].Attrs.Keys.Union(lp[j].Attrs.Keys)
                        .Where(key => !(lp[i].Attrs.TryGetValue(key, out var a) && lp[j].Attrs.TryGetValue(key, out var b) && a.GetRawText() == b.GetRawText())).ToList();
                    if (diff.Count == 0 || diff.Count == 1 && diff[0] is "material" or "waterproof" or "water_resistant" or "target_audience" or "brand") pairs++;
                }
        }
        Claim("F15", pairs >= 6, $"nearDuplicatePairs={N(pairs)}");

        int stockOne = products.Sum(p => p.Variants.Count(v => v.StockQuantity == 1)), allOut = products.Count(p => p.Data.IsActive && p.Variants.All(v => v.StockQuantity == 0)),
            inactiveWithStock = products.Sum(p => p.Variants.Count(v => !v.IsActive && v.StockQuantity > 0));
        Claim("F16", stockOne >= 5 && allOut == 9 && inactiveWithStock >= 3, $"stockOne={N(stockOne)} activeAllOutOfStock={N(allOut)} inactiveSkusWithStock={N(inactiveWithStock)}");
        var inactive = products.Count(p => !p.Data.IsActive);
        Claim("F17", inactive == 9, $"inactiveProducts={N(inactive)}");

        var contexts = new Dictionary<string, Regex>
        {
            ["summer_event"] = new("(אירוע|שמח|חתונ).{0,80}קיץ|קיץ.{0,80}(אירוע|שמח|חתונ)"),
            ["rainy_trip"] = new("גשם|גשום"),
            ["interview"] = new("ראיון"),
            ["school_first_day"] = new("בית הספר|בית ספר"),
            ["flight"] = new("טיס"),
        };
        var f18 = contexts.ToDictionary(c => c.Key, c => products.Where(p => c.Value.IsMatch(p.Data.DescriptionHe)).Select(p => p.Slug).ToList());
        Claim("F18", f18.Values.All(v => v.Count > 0) && f18.Values.SelectMany(v => v).Distinct().Count() >= 12,
            string.Join(" ", f18.Select(x => $"{x.Key}={N(x.Value.Count)}")));

        var f19 = new[] { "capacity_liters", "weight_g", "cushioning" }
            .Count(attr => _rules.LeafCodes.Keys.Any(l => products.Count(p => p.Leaf == l && p.Attrs.ContainsKey(attr)) >= 3));
        Claim("F19", f19 >= 3, $"attributesWithThreeProductsInALeaf={N(f19)}");

        var eu38 = products.Any(p => Avail(p, size: "38", system: "clothing_eu").Count > 0);
        var fw38 = products.Any(p => Avail(p, size: "38", system: "footwear_eu").Count > 0);
        var denimOutsideJeans = products.Count(p => p.Text("material") == "denim" && p.Leaf != "jeans");
        Claim("F20", eu38 && fw38 && denimOutsideJeans > 0, $"clothingEu38={eu38} footwearEu38={fw38} denimOutsideJeans={N(denimOutsideJeans)}");

        var no47 = !products.Any(p => p.Variants.Any(v => v.SizeLabel == "47"));
        var noGoldRunning = !products.Any(p => p.Leaf == "running-shoes" && p.Variants.Any(v => v.ColorCode == "gold"));
        Claim("F21", no47 && noGoldRunning && result["F03"].Ok, $"noSize47={no47} noGoldRunningShoe={noGoldRunning}");

        var at31990 = womenFootwear.Any(p => Avail(p, "white", "38", "footwear_eu").Any(v => Effective(v) == 319.90m));
        var white38Zero = womenFootwear.Any(p => p.Variants.Any(ZeroWhite38));
        var offWhite38 = womenFootwear.Any(p => Avail(p, "off_white", "38", "footwear_eu").Count > 0);
        Claim("F22", at31990 && white38Zero && offWhite38, $"at319.90={at31990} white38Zero={white38Zero} offWhite38={offWhite38}");

        var leavesTwoX = _rules.LeafCodes.Keys.Count(l =>
        {
            var e = products.Where(p => p.Leaf == l).SelectMany(p => Avail(p)).Select(Effective).ToList();
            return e.Count > 0 && e.Max() >= 2 * e.Min();
        });
        var threeColors = products.Count(p => p.ColorCodes.Count >= 3);
        Claim("F23", threeColors >= 10 && leavesTwoX >= 3, $"threeColors={N(threeColors)} leavesWithTwoXPrice={N(leavesTwoX)}");

        var modest = products.Count(p => p.List("style").Contains("modest"));
        var dressSkirt = products.Where(p => p.Leaf is "dresses" or "skirts").ToList();
        var dressSkirtModest = dressSkirt.Count(p => p.List("style").Contains("modest"));
        var failOne = dressSkirt.Count(p => p.ModestFailures is { Count: 1 } && !p.List("style").Contains("modest"));
        Claim("F24", modest >= 25 && failOne >= 3 && dressSkirtModest >= 3, $"modest={N(modest)} dressSkirtModest={N(dressSkirtModest)} dressSkirtFailingOne={N(failOne)}");

        var tops = _reg.Subtree("tops");
        var availableTops = products.Count(p => tops.Contains(p.Leaf) && Avail(p).Count > 0);
        Claim("F25", availableTops >= 40, $"availableTops={N(availableTops)}");

        int Kids(string audience) => products.Count(p => p.Root == "clothing" && p.Audience.SequenceEqual([audience]) && (Avail(p, size: "116").Count > 0 || Avail(p, size: "122").Count > 0));
        int girls = Kids("girls"), boys = Kids("boys");
        Claim("F26", girls >= 3 && boys >= 3, $"girls={N(girls)} boys={N(boys)}");
        return result;
    }
}

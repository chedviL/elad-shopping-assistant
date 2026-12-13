using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Shopping.Application.Catalog;
using Shopping.Application.Common;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;

namespace Shopping.Application.Search.Structured;

/// <summary>
/// Wire arguments → <see cref="NormalizedIntent"/> (spec §7.3), against the live Registry snapshot. Deterministic and pure.
/// Rules: every field, code, operator and value is checked against the Registry; nothing unknown is dropped or guessed
/// (an error with a JSON path is returned instead); scope is derived from the key; numbers are parsed exactly (invariant,
/// no rounding); units are converted only by the fixed table; contradictions inside a branch are rejected, never "repaired".
/// </summary>
public sealed partial class IntentNormalizer(CatalogSnapshot catalog, string schemaVersion)
{
    public const int MaxBranches = 2;
    public const int MaxMust = 12;
    public const int MaxPreferences = 12;
    public const int MaxValues = 20;
    public const int MaxSourceLength = 240;
    public const int MaxValueLength = 160;
    public const int MaxTextLength = 240;
    public const int MaxSemanticQueryLength = 300;
    public const int MaxQuantity = 100;

    private static readonly JsonSerializerOptions CanonicalJson = new(JsonSerializerDefaults.Web);
    private readonly IReadOnlyDictionary<string, AttributeDefinition> _definitions = catalog.DefinitionsByKey;
    private readonly HashSet<string> _capabilities = CatalogSchema.AvailableCapabilities(catalog).Select(c => c.Key).ToHashSet(StringComparer.Ordinal);

    /// <param name="inherited">Clauses carried over from the active search: their quotes come from earlier messages.</param>
    /// <param name="contextMessages">Earlier customer messages from the trusted context; a quote not in the current message
    /// may come from one of them (origin <c>context</c>).</param>
    public NormalizedIntent Normalize(SearchArguments arguments, string? messageId, string? originalMessage,
        IReadOnlySet<WireClause>? inherited = null, string pathPrefix = "search", IReadOnlyList<ContextMessage>? contextMessages = null)
    {
        if (arguments.Branches is null)
            throw new RequestValidationException("invalid_shape", $"{pathPrefix}.branches is required.");
        if (arguments.Branches.Count is 0 or > MaxBranches)
            throw new UnprocessableRequestException("invalid_branches", $"{pathPrefix}.branches", $"1..{MaxBranches} branches are allowed.");

        var context = new ClauseContext(messageId, originalMessage is null ? null : NormalizeForQuote(originalMessage), inherited,
            ContextQuotes(contextMessages));
        var branches = new List<IntentBranch>();
        for (var b = 0; b < arguments.Branches.Count; b++)
        {
            var must = arguments.Branches[b]?.Must
                ?? throw new RequestValidationException("invalid_shape", $"{pathPrefix}.branches[{b}].must is required.");
            if (must.Count > MaxMust)
                throw new UnprocessableRequestException("too_many_conditions", $"{pathPrefix}.branches[{b}].must", $"At most {MaxMust} conditions.");
            if (must.Count == 0 && arguments.Branches.Count > 1)
                throw new UnprocessableRequestException("empty_branch_in_or", $"{pathPrefix}.branches[{b}]",
                    "An empty branch next to another branch would cancel the OR.");

            var branchId = $"b{b + 1}";
            var requirements = new List<Requirement>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < must.Count; i++)
            {
                var requirement = NormalizeClause(must[i], $"{pathPrefix}.branches[{b}].must[{i}]", preference: false,
                    $"{branchId}r{requirements.Count + 1}", context);
                if (seen.Add(CanonicalString(requirement))) requirements.Add(requirement); // exact duplicates collapse
            }
            DetectContradictions(requirements, $"{pathPrefix}.branches[{b}]");
            var quantity = requirements.Where(r => r.Key == SearchFields.StockQuantity).Select(r => (int)r.Value.AsDecimal()).DefaultIfEmpty(1).Max();
            branches.Add(new IntentBranch(branchId, requirements, quantity));
        }

        var preferences = new List<Requirement>();
        var wirePreferences = arguments.Preferences ?? [];
        if (wirePreferences.Count > MaxPreferences)
            throw new UnprocessableRequestException("too_many_preferences", $"{pathPrefix}.preferences", $"At most {MaxPreferences} preferences.");
        for (var i = 0; i < wirePreferences.Count; i++)
        {
            var preference = NormalizeClause(wirePreferences[i], $"{pathPrefix}.preferences[{i}]", preference: true, $"p{preferences.Count + 1}", context);
            if (preferences.All(p => CanonicalString(p) != CanonicalString(preference))) preferences.Add(preference);
        }

        var sort = NormalizeSort(arguments.Options, $"{pathPrefix}.options");
        var semantic = arguments.SemanticQuery?.Trim();
        if (semantic is { Length: > MaxSemanticQueryLength })
            throw new UnprocessableRequestException("invalid_value", $"{pathPrefix}.semanticQuery", $"At most {MaxSemanticQueryLength} characters.");
        if (string.IsNullOrEmpty(semantic)) semantic = null;

        var sources = branches.SelectMany(b => b.Requirements).Concat(preferences)
            .Select(r => r.Source.MessageId).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var policy = new SearchPolicy("recommendable", "public", 1);
        var unsigned = new NormalizedIntent(schemaVersion, SearchFields.SemanticRulesVersion, branches, preferences, semantic, sort, policy, sources, "");
        return unsigned with { Fingerprint = Fingerprint(unsigned) };
    }

    /// <summary>get_products variant constraints: SKU-level color/size only, normalized with the same rules as search.
    /// A color or size the customer asked for earlier in the conversation ("size L", then "in black?") is quoted from one
    /// of <paramref name="contextMessages"/>, exactly as in search.</summary>
    public IReadOnlyList<Requirement> NormalizeVariantConstraints(IReadOnlyList<WireClause> clauses, string? messageId, string? originalMessage,
        IReadOnlyList<ContextMessage>? contextMessages = null)
    {
        const int MaxConstraints = 6;
        if (clauses.Count > MaxConstraints)
            throw new UnprocessableRequestException("too_many_conditions", "variantConstraints", $"At most {MaxConstraints} constraints.");
        var context = new ClauseContext(messageId, originalMessage is null ? null : NormalizeForQuote(originalMessage), null,
            ContextQuotes(contextMessages));
        var result = new List<Requirement>();
        for (var i = 0; i < clauses.Count; i++)
        {
            var path = $"variantConstraints[{i}]";
            if (clauses[i]?.Field is not (SearchFields.Color or SearchFields.ColorFamily or SearchFields.Size))
                throw new UnprocessableRequestException("unsupported_requirement", path + ".field", "Variant constraints accept color, color_family and size only.");
            result.Add(NormalizeClause(clauses[i], path, preference: false, $"v{i + 1}", context));
        }
        DetectContradictions(result, "variantConstraints");
        return result;
    }

    // ------------------------------------------------------------------------------------------------ one clause

    private sealed record ClauseContext(
        string? MessageId, string? NormalizedMessage, IReadOnlySet<WireClause>? Inherited,
        IReadOnlyList<(string MessageId, string Text)>? ContextMessages = null);

    private const int MaxContextMessages = 8;
    private const int MaxContextMessageLength = 2000;

    private static List<(string, string)>? ContextQuotes(IReadOnlyList<ContextMessage>? messages)
    {
        if (messages is null || messages.Count == 0) return null;
        if (messages.Count > MaxContextMessages)
            throw new UnprocessableRequestException("too_many_context_messages", "contextMessages", $"At most {MaxContextMessages} messages.");
        var list = new List<(string, string)>();
        for (var i = 0; i < messages.Count; i++)
        {
            var m = messages[i] ?? throw new RequestValidationException("invalid_shape", $"contextMessages[{i}] must be an object.");
            if (string.IsNullOrWhiteSpace(m.MessageId) || m.Text is null || m.Text.Length > MaxContextMessageLength)
                throw new UnprocessableRequestException("invalid_value", $"contextMessages[{i}]",
                    $"messageId and text (at most {MaxContextMessageLength} characters) are required.");
            list.Add((m.MessageId.Trim(), NormalizeForQuote(m.Text)));
        }
        return list;
    }

    private Requirement NormalizeClause(WireClause? clause, string path, bool preference, string id, ClauseContext context)
    {
        if (clause is null) throw new RequestValidationException("invalid_shape", $"{path} must be an object.");
        if (string.IsNullOrWhiteSpace(clause.Field)) throw new RequestValidationException("invalid_shape", $"{path}.field is required.");
        if (string.IsNullOrWhiteSpace(clause.Operator)) throw new RequestValidationException("invalid_shape", $"{path}.operator is required.");
        if (clause.Values is null) throw new RequestValidationException("invalid_shape", $"{path}.values is required.");

        var source = (clause.SourceText ?? "").Trim();
        if (source.Length == 0)
            throw new UnprocessableRequestException("missing_source", path + ".sourceText", "Every condition needs the customer's words that state it.");
        if (source.Length > MaxSourceLength)
            throw new UnprocessableRequestException("invalid_value", path + ".sourceText", $"At most {MaxSourceLength} characters.");
        var isInherited = context.Inherited?.Contains(clause) == true;
        var sourceMessageId = context.MessageId;
        var fromContext = false;
        if (!isInherited && context.NormalizedMessage is not null)
        {
            var quote = NormalizeForQuote(source);
            if (!context.NormalizedMessage.Contains(quote, StringComparison.Ordinal))
            {
                // Nullable projection: FirstOrDefault over value tuples would return a default tuple, never null.
                var earlier = context.ContextMessages?.Where(m => m.Text.Contains(quote, StringComparison.Ordinal))
                    .Select(m => ((string MessageId, string Text)?)m).FirstOrDefault();
                if (earlier is not { } found)
                    throw new UnprocessableRequestException("source_not_found", path + ".sourceText",
                        "The quoted words do not appear in the customer's message; a condition must come from the customer.");
                (sourceMessageId, fromContext) = (found.MessageId, true);
            }
        }

        var field = clause.Field.Trim();
        var op = clause.Operator.Trim();
        var values = clause.Values.Select(v => (v ?? "").Trim()).ToList();
        var isText = field == SearchFields.Text;
        var ordering = op is "lower" or "higher";
        if (ordering && !preference)
            throw new UnprocessableRequestException("invalid_operator", path + ".operator", "lower/higher are preferences, not hard requirements.");
        if (ordering ? values.Count != 0 : values.Count is 0 or > MaxValues)
            throw new UnprocessableRequestException("invalid_value", path + ".values",
                ordering ? "lower/higher take no values." : $"1..{MaxValues} values are required.");
        var maxLength = isText ? MaxTextLength : MaxValueLength;
        if (values.Any(v => v.Length == 0 || v.Length > maxLength))
            throw new UnprocessableRequestException("invalid_value", path + ".values", $"Values must be 1..{maxLength} characters.");
        if (preference && !SearchFields.PreferenceOperators.Contains(op))
            throw new UnprocessableRequestException("invalid_operator", path + ".operator", $"'{op}' is not a preference operator.");

        var (scope, key, canonicalOp, value) = Resolve(field, op, values, clause.Unit, path);
        (key, value) = GeneralColorAsFamily(key, value, source);
        (scope, key, canonicalOp, value) = SeasonAsSuitability(scope, key, canonicalOp, value, source);
        // Same scope as the quote check above: only where the original message is known (always in production).
        if (!isInherited && context.NormalizedMessage is not null) CheckQuoteSupportsValue(source, key, canonicalOp, value, path);
        var origin = isInherited ? "inherited" : fromContext ? "context" : "explicit";
        return new Requirement(id, scope, key, canonicalOp, value, preference ? "prefer" : "must",
            new RequirementSource(sourceMessageId, source, origin), isText ? "explicit_catalog_text" : "structured_only");
    }

    /// <summary>
    /// The quote proves words, not meaning (evaluation G5-F10, review C8). Three cheap checks catch the misuse seen in
    /// probes without trying to parse Hebrew: a quote must be a word, not one letter ("ב" appears in every message); a
    /// size with digits must quote those digits; and a negated quote ("לא שחור", "בלי אדום") cannot become a positive
    /// color, size or brand condition. Each is a recoverable error the model can fix (or ask).
    /// </summary>
    private static void CheckQuoteSupportsValue(string source, string key, string op, TypedValue value, string path)
    {
        var quote = NormalizeForQuote(source).Trim();
        var meaningful = quote.Count(char.IsLetterOrDigit);
        if (meaningful < 2 && !(meaningful == 1 && quote.All(c => char.IsAsciiLetterOrDigit(c) || char.IsWhiteSpace(c))))
            throw new UnprocessableRequestException("source_too_short", path + ".sourceText",
                "Quote the customer's words that state this condition (a whole word, not a single letter).");
        if (key == SearchFields.Size && op is "eq" or "in" or "neq")
        {
            foreach (var size in value.AsSizes())
            {
                var digits = new string(size.Label.Where(char.IsAsciiDigit).ToArray());
                if (digits.Length > 0 && !quote.Contains(digits, StringComparison.Ordinal))
                    throw new UnprocessableRequestException("source_mismatch", path + ".sourceText",
                        $"The quote does not contain the size '{size.Label}'. Quote the customer's words that state it.");
            }
        }
        var positive = op is "eq" or "in" or "contains" or "contains_any" or "contains_all";
        var negatable = key is SearchFields.Color or SearchFields.ColorFamily or SearchFields.Size or "brand";
        if (positive && negatable && NegatedQuote().IsMatch(quote))
            throw new UnprocessableRequestException("negated_source", path + ".sourceText",
                "The quoted words negate this value. For 'not X' use neq / not_contains, or ask the customer.");
    }

    [GeneratedRegex(@"(^|\s)(לא|בלי|ללא|אין|חוץ|מלבד)(\s|$)")]
    private static partial Regex NegatedQuote();

    /// <summary>
    /// Product decision S1: no "in" on numbers; the contract already says "one of several numbers" with OR branches
    /// (or a range). The rejection says how, so the model can repair the call in one step.
    /// </summary>
    private static string NumericInHint(string op, bool numeric) => op == "in" && numeric
        ? " For one of several numbers use OR: one branch per value (each branch repeats the other conditions), or a range with gte/lte."
        : "";

    /// <summary>
    /// Product decision S5: a general color ("כחול") means its whole family (navy, royal blue, light blue ...); an exact
    /// shade ("נייבי", "טורקיז") stays exact. A color condition whose codes are all family base colors (the code is also
    /// the family code: blue, white, gray ...) becomes a color_family condition, unless the customer's words ask for that
    /// exact shade ("בדיוק כחול", "דווקא לבן"). A list that names a specific shade is kept exact as a whole: one clause
    /// cannot mix the two fields. Same scope (SKU) and operators, so neq ("לא כחול") excludes the whole family too.
    /// </summary>
    private (string Key, TypedValue Value) GeneralColorAsFamily(string key, TypedValue value, string source)
    {
        if (key != SearchFields.Color || ExactShade().IsMatch(NormalizeForQuote(source))) return (key, value);
        var codes = value.AsCodes();
        var allBase = codes.Count > 0 && codes.All(code =>
            catalog.Colors.Any(c => c.Code == code) && catalog.Colors.Any(c => c.ColorFamily == code));
        return allBase ? (SearchFields.ColorFamily, value) : (key, value);
    }

    [GeneratedRegex(@"(^|\s)(בדיוק|דווקא|ספציפי|ספציפית)(\s|$)")]
    private static partial Regex ExactShade();

    /// <summary>
    /// Product decision S6 (evaluation S6 / review C7): "a hat for summer" asks for a product that suits summer, and an
    /// all-season product does. attribute.season contains &lt;season&gt; is therefore the same requirement as
    /// capability.supports_season. Two cases keep the exact catalog tag: "contains all_season", and a quote that asks
    /// for a dedicated seasonal product ("ייעודי לקיץ", "רק לחורף", "דווקא לקיץ"), which an all-season one is not.
    /// </summary>
    private (string Scope, string Key, string Op, TypedValue Value) SeasonAsSuitability(
        string scope, string key, string op, TypedValue value, string source)
    {
        if (key == "season" && op == "contains" && value.Value is string season && season != "all_season"
            && _capabilities.Contains(SearchFields.SupportsSeason) && !DedicatedSeason().IsMatch(NormalizeForQuote(source)))
            return (RequirementScopes.Derived, SearchFields.SupportsSeason, "eq", TypedValue.Code(season));
        return (scope, key, op, value);
    }

    [GeneratedRegex(@"(^|\s)(ייעודי|ייעודית|ייעודיים|ייעודיות|עונתי|עונתית|עונתיים|עונתיות|מיוחד|מיוחדת|במיוחד|רק|דווקא|בדיוק)(\s|$)")]
    private static partial Regex DedicatedSeason();

    private (string Scope, string Key, string Op, TypedValue Value) Resolve(string field, string op, List<string> values, string? unit, string path)
    {
        if (field.StartsWith(SearchFields.AttributePrefix, StringComparison.Ordinal))
            return ResolveAttribute(field[SearchFields.AttributePrefix.Length..], op, values, unit, path);
        if (field.StartsWith(SearchFields.CapabilityPrefix, StringComparison.Ordinal))
            return ResolveCapability(field[SearchFields.CapabilityPrefix.Length..], op, values, unit, path);

        var core = SearchFields.CoreFields.FirstOrDefault(f => f.Field == field)
            ?? throw new UnprocessableRequestException("unknown_field", path + ".field",
                $"Unknown field '{field}'. Use a core field, attribute.<key> or capability.<key>.");
        var numeric = field == SearchFields.EffectivePrice;
        if (op is "lower" or "higher")
        {
            if (!numeric) throw new UnprocessableRequestException("invalid_operator", path + ".operator", $"lower/higher need a numeric field, not '{field}'.");
            return (core.Scope, field, op, TypedValue.None);
        }
        if (!core.Operators.Contains(op))
            throw new UnprocessableRequestException("invalid_operator", path + ".operator",
                $"'{op}' is not allowed for {field}. Allowed: {string.Join(", ", core.Operators)}." + NumericInHint(op, numeric));
        if (unit is not null && field != SearchFields.EffectivePrice)
            throw new UnprocessableRequestException("invalid_value", path + ".unit", $"{field} takes no unit.");

        switch (field)
        {
            case SearchFields.Category:
                foreach (var code in values)
                    if (catalog.Categories.All(c => c.Slug != code))
                        throw new UnprocessableRequestException("unknown_category", path + ".values", $"Unknown category '{code}'.");
                return CodeValue(core.Scope, field, op, values, path);
            case SearchFields.Color:
                foreach (var code in values)
                    if (catalog.Colors.All(c => c.Code != code))
                        throw new UnprocessableRequestException("unknown_color", path + ".values", $"Unknown color '{code}'.");
                return CodeValue(core.Scope, field, op, values, path);
            case SearchFields.ColorFamily:
                foreach (var code in values)
                    if (catalog.Colors.All(c => c.ColorFamily != code))
                        throw new UnprocessableRequestException("unknown_color_family", path + ".values", $"Unknown color family '{code}'.");
                return CodeValue(core.Scope, field, op, values, path);
            case SearchFields.Size:
                var sizes = values.Select(v => ParseSize(v, path)).Distinct().ToList();
                if (op is "eq" or "neq" && sizes.Count != 1)
                    throw new UnprocessableRequestException("invalid_value", path + ".values", $"{op} takes one value" + (op == "eq" ? "; use in." : "."));
                // Spec §7.2: size negation where a size code exists; a SKU without a size is unknown, never "not 38".
                if (op == "neq") return (core.Scope, field, "neq", TypedValue.Size(sizes[0]));
                return sizes.Count == 1 ? (core.Scope, field, "eq", TypedValue.Size(sizes[0])) : (core.Scope, field, "in", TypedValue.Sizes(sizes));
            case SearchFields.EffectivePrice:
                if (unit is not null && !SearchFields.CurrencyUnits.Contains(unit.Trim(), StringComparer.OrdinalIgnoreCase))
                    throw new UnprocessableRequestException("unsupported_currency", path + ".unit", "Prices are in ILS only; no currency conversion.");
                var price = ParseDecimal(Single(values, path), path);
                // Exact: 300.00 and 300.01 are different bounds; more than 2 significant decimals is not a price (no silent rounding).
                if (price < 0 || price != Math.Round(price, 2))
                    throw new UnprocessableRequestException("invalid_value", path + ".values", "A price is a non-negative amount with at most 2 decimals.");
                return (core.Scope, field, op, TypedValue.Decimal(price));
            case SearchFields.OnSale:
                return (core.Scope, field, op, TypedValue.Boolean(ParseBoolean(Single(values, path), path)));
            case SearchFields.Quantity:
                var quantity = ParseDecimal(Single(values, path), path);
                if (quantity != Math.Floor(quantity) || quantity is < 1 or > MaxQuantity)
                    throw new UnprocessableRequestException("invalid_value", path + ".values", $"Quantity is a whole number 1..{MaxQuantity}.");
                return (core.Scope, SearchFields.StockQuantity, "gte", TypedValue.Integer((long)quantity));
            case SearchFields.Sku:
                return CodeValue(core.Scope, field, op, values.Select(v => v.ToUpperInvariant()).ToList(), path);
            case SearchFields.ProductSlug:
                return CodeValue(core.Scope, field, op, values.Select(v => v.ToLowerInvariant()).ToList(), path);
            case SearchFields.Text:
                return (core.Scope, field, op, TypedValue.Text(Single(values, path)));
            default:
                throw new UnprocessableRequestException("unknown_field", path + ".field", $"Unknown field '{field}'.");
        }
    }

    private (string, string, string, TypedValue) ResolveAttribute(string key, string op, List<string> values, string? unit, string path)
    {
        if (!_definitions.TryGetValue(key, out var definition) || !definition.IsActive)
            throw new UnprocessableRequestException("unknown_field", path + ".field", $"Unknown attribute '{key}'.");
        if (!definition.IsFilterable)
            throw new UnprocessableRequestException("unsupported_requirement", path + ".field",
                $"Attribute '{key}' cannot be filtered; state it as a text requirement.");

        var type = definition.DataType;
        if (op is "lower" or "higher")
        {
            if (!type.IsNumeric()) throw new UnprocessableRequestException("invalid_operator", path + ".operator", $"lower/higher need a numeric attribute, not '{key}'.");
            return (RequirementScopes.Product, key, op, TypedValue.None);
        }
        var allowed = SearchFields.AttributeOperators(type);
        if (!allowed.Contains(op))
            throw new UnprocessableRequestException("invalid_operator", path + ".operator",
                $"'{op}' is not allowed for {type.ToCode()} attribute '{key}'. Allowed: {string.Join(", ", allowed)}."
                + NumericInHint(op, type.IsNumeric()));
        if (unit is not null && !type.IsNumeric())
            throw new UnprocessableRequestException("invalid_value", path + ".unit", $"Attribute '{key}' takes no unit.");

        switch (type)
        {
            case AttributeDataType.Boolean:
                return (RequirementScopes.Product, key, op, TypedValue.Boolean(ParseBoolean(Single(values, path), path)));
            case AttributeDataType.Integer or AttributeDataType.Decimal:
                var number = ConvertUnit(ParseDecimal(Single(values, path), path), unit, definition.Unit, path);
                return (RequirementScopes.Product, key, op, TypedValue.Decimal(number));
            case AttributeDataType.Enum or AttributeDataType.EnumList:
                foreach (var code in values)
                    if (!definition.IsAllowedValue(code))
                        throw new UnprocessableRequestException("unknown_value", path + ".values",
                            $"'{code}' is not a value of '{key}'. Allowed: {string.Join(", ", definition.AllowedValues!.Select(v => v.Value))}.");
                return CodeValue(RequirementScopes.Product, key, op, values, path);
            default:
                throw new UnprocessableRequestException("unsupported_requirement", path + ".field", $"Attribute '{key}' cannot be filtered.");
        }
    }

    private (string, string, string, TypedValue) ResolveCapability(string key, string op, List<string> values, string? unit, string path)
    {
        if (!_capabilities.Contains(key))
            throw new UnprocessableRequestException("unknown_field", path + ".field", $"Unknown capability '{key}'.");
        var capability = SearchFields.Capabilities.Single(c => c.Key == key);
        if (!capability.Operators.Contains(op))
            throw new UnprocessableRequestException("invalid_operator", path + ".operator",
                $"'{op}' is not allowed for capability '{key}'. Allowed: {string.Join(", ", capability.Operators)}.");
        switch (key)
        {
            case SearchFields.SupportsLightRain:
                if (!ParseBoolean(Single(values, path), path))
                    throw new UnprocessableRequestException("unsupported_requirement", path + ".values",
                        "Only 'true' is supported; for 'not for rain' ask about the specific attribute.");
                return (RequirementScopes.Derived, key, op, TypedValue.Boolean(true));
            case SearchFields.SupportsLaptopInches:
                var inches = ConvertUnit(ParseDecimal(Single(values, path), path), unit, "in", path);
                return (RequirementScopes.Derived, key, op, TypedValue.Decimal(inches));
            case SearchFields.SupportsSeason:
                var season = Single(values, path);
                var definition = _definitions["season"];
                if (!definition.IsAllowedValue(season) || season == "all_season")
                    throw new UnprocessableRequestException("unknown_value", path + ".values",
                        $"'{season}' is not a season. For all-season products use attribute.season contains all_season.");
                return (RequirementScopes.Derived, key, op, TypedValue.Code(season));
            default:
                throw new UnprocessableRequestException("unknown_field", path + ".field", $"Unknown capability '{key}'.");
        }
    }

    // ------------------------------------------------------------------------------------------------ values

    private static (string, string, string, TypedValue) CodeValue(string scope, string key, string op, List<string> values, string path)
    {
        var distinct = values.Distinct(StringComparer.Ordinal).ToList();
        switch (op)
        {
            case "eq" or "neq" or "contains" or "not_contains":
                if (distinct.Count != 1)
                    throw new UnprocessableRequestException("invalid_value", path + ".values", $"{op} takes one value; use in / contains_any.");
                return (scope, key, op, TypedValue.Code(distinct[0]));
            case "in":
                return distinct.Count == 1 ? (scope, key, "eq", TypedValue.Code(distinct[0])) : (scope, key, op, TypedValue.Codes(distinct));
            case "contains_any" or "contains_all":
                return distinct.Count == 1 ? (scope, key, "contains", TypedValue.Code(distinct[0])) : (scope, key, op, TypedValue.Codes(distinct));
            default:
                throw new UnprocessableRequestException("invalid_operator", path + ".operator", $"'{op}' is not allowed here.");
        }
    }

    private static string Single(List<string> values, string path) =>
        values.Count == 1 ? values[0] : throw new UnprocessableRequestException("invalid_value", path + ".values", "Exactly one value is required.");

    [GeneratedRegex(@"^-?\d{1,9}(\.\d{1,6})?$")]
    private static partial Regex DecimalPattern();

    private static decimal ParseDecimal(string text, string path) =>
        DecimalPattern().IsMatch(text) && decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d)
            ? d
            : throw new UnprocessableRequestException("invalid_value", path + ".values", $"'{text}' is not a plain decimal number (e.g. 300 or 22.5).");

    private static bool ParseBoolean(string text, string path) => text.ToLowerInvariant() switch
    {
        "true" => true,
        "false" => false,
        _ => throw new UnprocessableRequestException("invalid_value", path + ".values", $"'{text}' is not true or false."),
    };

    private static SizeKey ParseSize(string text, string path)
    {
        var separator = text.IndexOf(':');
        if (separator <= 0 || separator == text.Length - 1)
            throw new UnprocessableRequestException("ambiguous_size", path + ".values",
                $"Size '{text}' needs its system (system:label, e.g. footwear_eu:38); sizes never match across systems.");
        var system = text[..separator].Trim();
        if (!SizeSystems.All.Contains(system))
            throw new UnprocessableRequestException("invalid_value", path + ".values",
                $"Unknown size system '{system}'. Supported: {string.Join(", ", SizeSystems.All)}.");
        // A label the catalog does not carry (e.g. footwear_eu:47) is valid input: it simply matches nothing.
        return new SizeKey(system, text[(separator + 1)..].Trim().ToUpperInvariant());
    }

    /// <summary>Exact conversion to the attribute's canonical unit. No unit = already in the canonical unit.</summary>
    private static decimal ConvertUnit(decimal value, string? unit, string? canonical, string path)
    {
        if (unit is null || canonical is null)
        {
            if (unit is not null) throw new UnprocessableRequestException("invalid_value", path + ".unit", "This attribute has no unit.");
            return value;
        }
        if (!SearchFields.UnitConversions.TryGetValue(unit.Trim(), out var conversion) || conversion.Unit != canonical)
            throw new UnprocessableRequestException("unsupported_unit", path + ".unit", $"Cannot convert '{unit}' to '{canonical}'.");
        return value * conversion.Factor;
    }

    // ------------------------------------------------------------------------------------------------ logic

    /// <summary>Known contradictions inside one AND branch (spec §7.2): different eq on one scalar, eq vs neq, empty numeric range.</summary>
    private static void DetectContradictions(IReadOnlyList<Requirement> requirements, string path)
    {
        foreach (var group in requirements.Where(r => r.Scope != RequirementScopes.Text && r.Key != SearchFields.Category).GroupBy(r => r.Key))
        {
            var eqValues = group.Where(r => r.Operator == "eq").Select(r => ValueString(r.Value)).Distinct().ToList();
            if (eqValues.Count > 1)
                throw new UnprocessableRequestException("contradiction", path, $"'{group.Key}' cannot equal {string.Join(" and ", eqValues)} at once.");
            var neqValues = group.Where(r => r.Operator == "neq").Select(r => ValueString(r.Value)).ToHashSet();
            if (eqValues.Count == 1 && neqValues.Contains(eqValues[0]))
                throw new UnprocessableRequestException("contradiction", path, $"'{group.Key}' cannot both equal and not equal {eqValues[0]}.");

            var numeric = group.Where(r => r.Value.Kind is "decimal" or "integer").ToList();
            if (numeric.Count < 2) continue;
            (decimal Value, bool Strict)? lower = null, upper = null;
            foreach (var r in numeric)
            {
                var v = r.Value.AsDecimal();
                if (r.Operator is "gt" or "gte" or "eq" && (lower is null || v > lower.Value.Value || v == lower.Value.Value && r.Operator == "gt"))
                    lower = (v, r.Operator == "gt");
                if (r.Operator is "lt" or "lte" or "eq" && (upper is null || v < upper.Value.Value || v == upper.Value.Value && r.Operator == "lt"))
                    upper = (v, r.Operator == "lt");
            }
            if (lower is { } lo && upper is { } up && (lo.Value > up.Value || lo.Value == up.Value && (lo.Strict || up.Strict)))
                throw new UnprocessableRequestException("contradiction", path, $"No value of '{group.Key}' satisfies both bounds.");
        }
    }

    private IntentSort NormalizeSort(WireOptions? options, string path)
    {
        var by = options?.SortBy?.Trim() ?? "relevance";
        if (!SearchFields.SortOptions.Contains(by))
            throw new UnprocessableRequestException("invalid_sort", path + ".sortBy", $"sortBy must be one of {string.Join(", ", SearchFields.SortOptions)}.");
        var attribute = options?.SortAttribute?.Trim();
        if (by is not ("attribute_asc" or "attribute_desc"))
        {
            if (attribute is not null)
                throw new UnprocessableRequestException("invalid_sort", path + ".sortAttribute", "sortAttribute is only for attribute_asc/attribute_desc.");
            return new IntentSort(by, null);
        }
        if (attribute?.StartsWith(SearchFields.AttributePrefix, StringComparison.Ordinal) == true) attribute = attribute[SearchFields.AttributePrefix.Length..];
        if (attribute is null || !_definitions.TryGetValue(attribute, out var definition) || !definition.IsActive || !definition.DataType.IsNumeric())
            throw new UnprocessableRequestException("invalid_sort", path + ".sortAttribute", "attribute sort needs a numeric Registry attribute.");
        return new IntentSort(by, attribute);
    }

    internal static string ValueString(TypedValue value) => JsonSerializer.Serialize(value, CanonicalJson);

    internal static string CanonicalString(Requirement r) => $"{r.Scope}|{r.Key}|{r.Operator}|{ValueString(r.Value)}";

    /// <summary>Deterministic over the canonical requirements, independent of input order (AND and OR are commutative).</summary>
    private static string Fingerprint(NormalizedIntent intent)
    {
        var canonical = new
        {
            intent.SchemaVersion,
            intent.SemanticRulesVersion,
            branches = intent.Branches.Select(b => b.Requirements.Select(CanonicalString).Order(StringComparer.Ordinal).ToList())
                .Select(list => string.Join("&", list)).Order(StringComparer.Ordinal).ToList(),
            preferences = intent.Preferences.Select(CanonicalString).Order(StringComparer.Ordinal).ToList(),
            intent.Sort,
            intent.SemanticQuery,
        };
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(canonical, CanonicalJson)));
        return "sha256:" + Convert.ToHexStringLower(hash);
    }

    /// <summary>Quote matching ignores case, niqqud, punctuation variants of geresh/gershayim and repeated whitespace.</summary>
    internal static string NormalizeForQuote(string text)
    {
        var builder = new StringBuilder(text.Length);
        var space = false;
        foreach (var ch in text.Normalize(NormalizationForm.FormC))
        {
            if (ch is >= '֑' and <= 'ׇ' && ch != '־') continue; // niqqud and cantillation marks
            var c = ch switch
            {
                '״' or '“' or '”' => '"',
                '׳' or '‘' or '’' or '`' => '\'',
                '־' or '–' or '—' => '-',
                _ => char.ToLowerInvariant(ch),
            };
            if (char.IsWhiteSpace(c)) { space = true; continue; }
            if (space && builder.Length > 0) builder.Append(' ');
            space = false;
            builder.Append(c);
        }
        return builder.ToString();
    }
}

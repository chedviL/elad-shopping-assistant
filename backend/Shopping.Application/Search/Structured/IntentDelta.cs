using Shopping.Application.Common;

namespace Shopping.Application.Search.Structured;

/// <summary>
/// Applies <c>refine_search</c> changes to the active search (spec §6.3, P0 rules). The result is plain search arguments that
/// are then normalized in full, so a refined search is validated exactly like a new one. Field identity is the wire field
/// string (<c>color</c>, <c>attribute.material</c>). Nothing is dropped silently: removing or expanding a field the active
/// search does not have is an error, and a change that would leave an OR search ambiguous asks for clarification.
/// </summary>
public static class IntentDelta
{
    public sealed record Result(SearchArguments Arguments, IReadOnlySet<WireClause> Inherited, IReadOnlyList<string> Warnings);

    public const int MaxChanges = 12;

    public static Result Apply(SearchArguments active, RefineArguments refine)
    {
        if (refine.Changes is null)
            throw new RequestValidationException("invalid_shape", "refine.changes is required (may be empty).");
        if (refine.Changes.Count > MaxChanges)
            throw new UnprocessableRequestException("too_many_changes", "refine.changes", $"At most {MaxChanges} changes.");
        if (active.Branches is null || active.Branches.Count == 0)
            throw new RequestValidationException("invalid_shape", "activeSearch.branches is required.");

        var inherited = new HashSet<WireClause>(ReferenceEqualityComparer.Instance);
        foreach (var clause in active.Branches.SelectMany(b => b.Must ?? [])) inherited.Add(clause);
        foreach (var clause in active.Preferences ?? []) inherited.Add(clause);

        var warnings = new List<string>();
        var branches = active.Branches.Select(b => (b.Must ?? []).ToList()).ToList();
        if (refine.Changes.Count > 0 && branches.Count > 1)
            throw new UnprocessableRequestException("refine_requires_single_branch", "refine.changes",
                "The active search has OR branches; say which option to change.");

        for (var i = 0; i < refine.Changes.Count; i++)
        {
            var change = refine.Changes[i];
            var path = $"refine.changes[{i}]";
            if (string.IsNullOrWhiteSpace(change.Field))
                throw new UnprocessableRequestException("invalid_field", path + ".field", "A change needs a field.");
            if (string.IsNullOrWhiteSpace(change.SourceText))
                throw new UnprocessableRequestException("missing_source", path + ".sourceText", "A change needs the customer's words.");
            var clauses = change.Clauses ?? [];
            for (var c = 0; c < clauses.Count; c++)
                if (!string.Equals(clauses[c].Field, change.Field, StringComparison.Ordinal))
                    throw new UnprocessableRequestException("invalid_delta", $"{path}.clauses[{c}].field",
                        $"A change on '{change.Field}' can only contain clauses on that field.");

            var must = branches[0];
            var existing = must.Where(c => c.Field == change.Field).ToList();
            switch (change.Operation)
            {
                case "add":
                    RequireClauses(clauses, path);
                    must.AddRange(clauses);
                    break;
                case "replace":
                    RequireClauses(clauses, path);
                    must.RemoveAll(c => c.Field == change.Field);
                    must.AddRange(clauses);
                    break;
                case "remove":
                    if (clauses.Count > 0)
                        throw new UnprocessableRequestException("invalid_delta", path + ".clauses", "remove takes no clauses.");
                    if (existing.Count == 0)
                        throw new UnprocessableRequestException("delta_target_missing", path, $"The active search has no condition on '{change.Field}'.");
                    must.RemoveAll(c => c.Field == change.Field);
                    break;
                case "expand":
                    RequireClauses(clauses, path);
                    // Expanding keeps every value already asked for and adds the new ones: eq/in -> in, and on a list
                    // attribute ("גם לגברים" after "לנשים") contains/contains_any -> contains_any (product decision S4).
                    // contains_all is not expanded: "all of" plus more values is a narrower search, not a wider one.
                    var single = existing.Count == 1 ? existing[0] : null;
                    var expandOperator = single?.Operator switch
                    {
                        "eq" or "in" when clauses.All(c => c.Operator is "eq" or "in") => "in",
                        "contains" or "contains_any" when clauses.All(c => c.Operator is "contains" or "contains_any") => "contains_any",
                        _ => null,
                    };
                    if (single is null || expandOperator is null)
                        throw new UnprocessableRequestException("delta_target_missing", path,
                            $"expand needs exactly one eq/in (or, on a list attribute, contains/contains_any) condition on '{change.Field}' " +
                            "in the active search, and new values with a matching operator.");
                    var values = single.Values.Concat(clauses.SelectMany(c => c.Values)).Distinct(StringComparer.Ordinal).ToList();
                    var merged = new WireClause(change.Field, expandOperator, values, change.SourceText, single.Unit);
                    must[must.IndexOf(single)] = merged;
                    break;
                default:
                    throw new UnprocessableRequestException("invalid_operation", path + ".operation",
                        "operation must be add, replace, remove or expand.");
            }
        }

        if (refine.Alternatives == true) warnings.Add("alternatives_not_supported");

        var preferences = MergePreferences(active.Preferences ?? [], refine);
        var arguments = new SearchArguments(
            branches.Select(m => new WireBranch(m)).ToList(),
            preferences,
            refine.SemanticQuery ?? active.SemanticQuery,
            refine.Options ?? active.Options);
        return new Result(arguments, inherited, warnings);
    }

    private static void RequireClauses(IReadOnlyList<WireClause> clauses, string path)
    {
        if (clauses.Count == 0)
            throw new UnprocessableRequestException("invalid_delta", path + ".clauses", "This operation needs at least one clause.");
    }

    /// <summary>New preferences replace the preferences of the same fields only; removePreferenceFields drops fields.</summary>
    private static List<WireClause> MergePreferences(IReadOnlyList<WireClause> active, RefineArguments refine)
    {
        var remove = (refine.RemovePreferenceFields ?? []).ToHashSet(StringComparer.Ordinal);
        var replaced = (refine.Preferences ?? []).Select(p => p.Field).ToHashSet(StringComparer.Ordinal);
        if (remove.Overlaps(replaced))
            throw new UnprocessableRequestException("ambiguous_preference_change", "refine.removePreferenceFields",
                "The same preference field is both removed and replaced.");
        foreach (var field in remove)
            if (active.All(p => p.Field != field))
                throw new UnprocessableRequestException("delta_target_missing", "refine.removePreferenceFields",
                    $"The active search has no preference on '{field}'.");

        return active.Where(p => !remove.Contains(p.Field) && !replaced.Contains(p.Field))
            .Concat(refine.Preferences ?? [])
            .ToList();
    }
}

namespace Shopping.Domain.Attributes;

/// <summary>One reason a product's attribute set is invalid. <see cref="Code"/> is stable for callers and tests.</summary>
public sealed record AttributeViolation(string Code, string Key, string Message)
{
    public override string ToString() => $"{Code} ({Key}): {Message}";
}

/// <summary>
/// Centralized validation of product attribute values against the registry and the attributes
/// effective for the product's primary category. Pure: all data is passed in.
/// </summary>
public static class AttributeValidator
{
    /// <param name="values">The product's attributes.</param>
    /// <param name="registryByKey">Every definition in the registry (active or not), by key.</param>
    /// <param name="effective">Attributes applicable to the product's primary category (inheritance resolved).</param>
    /// <param name="requireComplete">True when publishing (or validating a published product): required attributes must be present.</param>
    public static IReadOnlyList<AttributeViolation> Validate(
        ProductAttributes values,
        IReadOnlyDictionary<string, AttributeDefinition> registryByKey,
        IReadOnlyList<EffectiveAttribute> effective,
        bool requireComplete)
    {
        var violations = new List<AttributeViolation>();
        var applicable = effective.ToDictionary(e => e.Definition.Key, StringComparer.Ordinal);

        foreach (var (key, value) in values.Entries)
        {
            if (!registryByKey.TryGetValue(key, out var definition))
            {
                violations.Add(new("unknown_attribute", key, "Attribute is not defined in the registry."));
                continue;
            }
            if (!definition.IsActive)
            {
                violations.Add(new("inactive_attribute", key, "Attribute is no longer active."));
                continue;
            }
            if (!applicable.ContainsKey(key))
            {
                violations.Add(new("attribute_not_applicable", key, "Attribute does not apply to the product's primary category."));
                continue;
            }
            var problem = CheckValue(definition, value);
            if (problem is not null) violations.Add(problem);
        }

        if (requireComplete)
        {
            violations.AddRange(effective
                .Where(e => e.IsRequired && !values.Contains(e.Definition.Key))
                .Select(e => new AttributeViolation("missing_required_attribute", e.Definition.Key,
                    "Required attribute is missing; an unknown value cannot satisfy a requirement.")));
        }

        return violations;
    }

    /// <summary>Type/value check for one value against its definition; null when valid.</summary>
    public static AttributeViolation? CheckValue(AttributeDefinition definition, AttributeValue value)
    {
        var key = definition.Key;
        AttributeViolation Invalid(string message) => new("invalid_attribute_value", key, message);

        switch (definition.DataType)
        {
            case AttributeDataType.Boolean:
                return value.Kind == AttributeValueKind.Boolean ? null : Invalid("Expected true or false.");

            case AttributeDataType.Integer:
                if (value.Kind != AttributeValueKind.Number) return Invalid($"Expected a whole number{UnitHint(definition)}.");
                return decimal.Truncate(value.Number) == value.Number ? null : Invalid("Expected a whole number, not a fraction.");

            case AttributeDataType.Decimal:
                return value.Kind == AttributeValueKind.Number ? null : Invalid($"Expected a number{UnitHint(definition)}.");

            case AttributeDataType.Text:
                if (value.Kind != AttributeValueKind.Text) return Invalid("Expected text.");
                return string.IsNullOrWhiteSpace(value.Text) || value.Text!.Length > AttributeDefinition.TextValueMaxLength
                    ? Invalid($"Text must be 1..{AttributeDefinition.TextValueMaxLength} characters; omit the key when unknown.")
                    : null;

            case AttributeDataType.Enum:
                if (value.Kind != AttributeValueKind.Text) return Invalid("Expected one allowed value code.");
                return definition.IsAllowedValue(value.Text!)
                    ? null
                    : new("invalid_enum_value", key, $"'{value.Text}' is not an allowed value.");

            case AttributeDataType.EnumList:
                if (value.Kind != AttributeValueKind.TextList) return Invalid("Expected a list of allowed value codes.");
                var list = value.TextList!;
                if (list.Count == 0) return Invalid("A list must not be empty; omit the key when unknown.");
                if (list.Distinct(StringComparer.Ordinal).Count() != list.Count) return Invalid("List values must be unique.");
                var bad = list.FirstOrDefault(v => !definition.IsAllowedValue(v));
                return bad is null ? null : new("invalid_enum_value", key, $"'{bad}' is not an allowed value.");

            default:
                return Invalid("Unsupported data type.");
        }
    }

    private static string UnitHint(AttributeDefinition d) => d.Unit is null ? string.Empty : $" in '{d.Unit}'";
}

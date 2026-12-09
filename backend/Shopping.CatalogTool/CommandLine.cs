using Shopping.CatalogTool.Validation;

namespace Shopping.CatalogTool;

/// <summary>Minimal argument parser: a command, then --name value options and --flag switches.</summary>
internal sealed class CommandLine
{
    public const string Usage = """
        usage:
          catalog-tool validate --registry <dir> (--release <dir> | --products <file> [--products <file> ...])
                                [--mode final|batch] [--allow-pending-images] [--suppressions <file>] [--report <file>]
          catalog-tool import   --registry <dir> --release <dir> --target-database <name>
                                [--dry-run] [--allow-pending-images] [--suppressions <file>] [--report <file>]
          catalog-tool attach-images --file <image-attachments.json> --target-database <name> [--dry-run] [--report <file>]
          catalog-tool update-descriptions --registry <dir> --release <dir> --target-database <name>
                                [--dry-run] [--allow-pending-images] [--suppressions <file>] [--report <file>]
          catalog-tool migrate  --target-database <name>
        The database connection string is read from the CATALOG_DB_CONNECTION environment variable only.
        """;

    private static readonly HashSet<string> Flags = ["--dry-run", "--allow-pending-images"];
    private static readonly HashSet<string> Repeatable = ["--products"];
    private static readonly HashSet<string> Known =
        ["--registry", "--release", "--products", "--mode", "--suppressions", "--report", "--target-database", "--file", .. Flags];

    private readonly Dictionary<string, List<string>> _values = new(StringComparer.Ordinal);

    public required string Command { get; init; }

    public static CommandLine Parse(string[] args)
    {
        if (args.Length == 0) throw new InputException(Usage);
        var cli = new CommandLine { Command = args[0] };
        for (var i = 1; i < args.Length; i++)
        {
            var name = args[i];
            if (!Known.Contains(name)) throw new InputException($"Unknown option '{name}'.\n{Usage}");
            if (Flags.Contains(name)) { cli._values[name] = ["true"]; continue; }
            if (i + 1 >= args.Length) throw new InputException($"Option {name} needs a value.");
            if (cli._values.ContainsKey(name) && !Repeatable.Contains(name)) throw new InputException($"Option {name} given twice.");
            cli._values.TryAdd(name, []);
            cli._values[name].Add(args[++i]);
        }
        return cli;
    }

    public bool Flag(string name) => _values.ContainsKey(name);

    public string? Optional(string name) => _values.TryGetValue(name, out var v) ? v[0] : null;

    public string Required(string name) => Optional(name) ?? throw new InputException($"Missing required option {name}.\n{Usage}");

    public IReadOnlyList<string> All(string name) => _values.TryGetValue(name, out var v) ? v : [];
}

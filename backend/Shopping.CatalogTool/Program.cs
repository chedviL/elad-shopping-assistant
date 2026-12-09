using Shopping.CatalogTool.Validation;

namespace Shopping.CatalogTool;

/// <summary>
/// catalog-tool, contract v2.1 §15-§16. Exit codes: 0 = no errors, 1 = errors, 2 = input or usage failure.
/// (An explicit class in a namespace, not top-level statements: the integration tests also see the API's Program.)
/// </summary>
internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        try
        {
            var cli = CommandLine.Parse(args);
            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
            return cli.Command switch
            {
                "validate" => await Commands.ValidateAsync(cli),
                "import" => await Commands.ImportAsync(cli, cts.Token),
                "attach-images" => await Commands.AttachImagesAsync(cli, cts.Token),
                "update-descriptions" => await Commands.UpdateDescriptionsAsync(cli, cts.Token),
                "migrate" => await Commands.MigrateAsync(cli, cts.Token),
                _ => throw new InputException(CommandLine.Usage),
            };
        }
        catch (InputException ex)
        {
            Console.Error.WriteLine($"input error: {ex.Message}");
            return 2;
        }
    }
}

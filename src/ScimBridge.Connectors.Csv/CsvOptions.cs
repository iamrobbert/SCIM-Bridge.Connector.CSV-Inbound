using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ScimBridge.Connectors.Csv;

/// <summary>Settings for the CSV import, bound from the "Csv" section (Csv__Path etc.).</summary>
public sealed class CsvOptions
{
    public const string SectionName = "Csv";

    /// <summary>The file to import, for example /data/users.csv. Read again on every run.</summary>
    public string Path { get; set; } = "";

    public string Delimiter { get; set; } = ",";
}

public static class CsvServiceCollectionExtensions
{
    /// <summary>Registers what <see cref="CsvConnector"/> needs: its options.</summary>
    public static IServiceCollection AddCsvFile(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CsvOptions>()
            .Bind(configuration.GetSection(CsvOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Path), "Csv__Path is required")
            .Validate(o => !string.IsNullOrEmpty(o.Delimiter), "Csv__Delimiter must not be empty")
            .ValidateOnStart();
        return services;
    }
}

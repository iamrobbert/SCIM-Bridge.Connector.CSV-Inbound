using Microsoft.Extensions.Options;
using ScimBridge.TestKit;

namespace ScimBridge.Connectors.Csv.Tests;

/// <summary>Runs on the sample file, so that keeps matching the connector.</summary>
public class CsvImporterConformanceTests : UserImporterConformanceTests
{
    protected override ValueTask<IUserImporter> CreateUserImporterAsync() => ValueTask.FromResult<IUserImporter>(
        new CsvConnector(Options.Create(new CsvOptions { Path = Path.Combine(AppContext.BaseDirectory, "users.csv") })));
}

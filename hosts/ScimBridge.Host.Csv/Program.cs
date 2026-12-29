using ScimBridge;
using ScimBridge.Connectors.Csv;

// Imports one CSV file into Entra, on the schedule in Inbound__Schedule or once with the "import" argument.
var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o =>
{
    o.IncludeScopes = true; // carries the CorrelationId on every line
    o.UseUtcTimestamp = true;
    o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
});

builder.Services.AddCsvFile(builder.Configuration);
builder.Services
    .AddScimBridge(builder.Configuration)
    .AddConnector<CsvConnector>();

return await builder.Build().RunScimBridgeAsync(args);

using ClickHouse.Driver;
using ClickHouse.Driver.ADO;
using Microsoft.Extensions.Options;
using Private_Universalis_v2_Ingestion;
using Private_Universalis_v2_Ingestion.Configuration;
using Private_Universalis_v2_Ingestion.Monitoring;
using Private_Universalis_v2_Ingestion.Spooling;
using Private_Universalis_v2_Ingestion.WebSocket;
using Private_Universalis_v2_Storage.Configuration;

var builder = Host.CreateApplicationBuilder(args);

// Load Universalis configuration.
var universalisOptions =
    builder.Configuration
        .GetSection(UniversalisOptions.SectionName)
        .Get<UniversalisOptions>()
    ?? new UniversalisOptions();

builder.Services.AddSingleton(universalisOptions);

// Load ingestion configuration.
var ingestionOptions =
    builder.Configuration
        .GetSection(IngestionOptions.SectionName)
        .Get<IngestionOptions>()
    ?? new IngestionOptions();

builder.Services.AddSingleton(ingestionOptions);

// Register the spool writer.
builder.Services.AddSingleton<SpoolWriter>(_ =>
    new SpoolWriter(
        ingestionOptions.SpoolDirectory,
        ingestionOptions.MaxSegmentSizeMB));

// Register the WebSocket receiver.
builder.Services.AddSingleton<WebSocketReceiver>();

// Register the background Worker.
builder.Services.AddHostedService<Worker>();

builder.Services.AddSingleton<
    IUniversalisWebSocketFactory,
    ClientWebSocketFactory>();

builder.Services.AddSingleton<IngestionMetrics>();
builder.Services.AddHostedService<IngestionMonitor>();

builder.Services.Configure<ClickHouseOptions>(
    builder.Configuration.GetSection(ClickHouseOptions.SectionName));

builder.Services.AddSingleton<ClickHouseClient>(serviceProvider =>
{
    var options = serviceProvider
        .GetRequiredService<IOptions<ClickHouseOptions>>()
        .Value;

    if (string.IsNullOrWhiteSpace(options.Password))
    {
        throw new InvalidOperationException(
            "ClickHouse password is missing from configuration.");
    }

    var settings = new ClickHouseClientSettings
    {
        Host = options.Host,
        Port = checked((ushort)options.Port),
        Protocol = options.Protocol,
        Database = options.Database,
        Username = options.Username,
        Password = options.Password
    };

    return new ClickHouseClient(settings);
});

var host = builder.Build();

// Recover interrupted spool segments before ingestion starts.
var recovery = new SpoolRecovery();

var recoveryResults = await recovery.RecoverDirectoryAsync(
    ingestionOptions.SpoolDirectory);

foreach (var result in recoveryResults)
{
    Console.WriteLine(
        $"Recovered {result.RecordsRecovered} records from " +
        $"{Path.GetFileName(result.FilePath)}. " +
        $"Removed {result.BytesRemoved} incomplete bytes.");
}

if (args.Contains("--test-clickhouse", StringComparer.OrdinalIgnoreCase))
{
    var clickHouseClient = host.Services
        .GetRequiredService<ClickHouseClient>();

    var result = await clickHouseClient.ExecuteScalarAsync("SELECT 1");

    Console.WriteLine($"ClickHouse connection successful. Result: {result}");

    return;
}

await host.RunAsync();

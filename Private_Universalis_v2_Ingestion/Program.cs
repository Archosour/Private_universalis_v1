using ClickHouse.Driver;
using ClickHouse.Driver.ADO;
using Microsoft.Extensions.Options;
using Private_Universalis_v2_Ingestion;
using Private_Universalis_v2_Ingestion.Configuration;
using Private_Universalis_v2_Ingestion.Monitoring;
using Private_Universalis_v2_Ingestion.Spooling;
using Private_Universalis_v2_Ingestion.WebSocket;
using Private_Universalis_v2_Storage.Configuration;
using Private_Universalis_v2_Storage.Events;

using MongoDB.Bson;
using Private_Universalis_v2_Contracts.Events;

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

builder.Services.AddSingleton<RawEventWriter>();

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

if (args.Contains("--test-raw-insert", StringComparer.OrdinalIgnoreCase))
{
    var writer = host.Services.GetRequiredService<RawEventWriter>();
    var client = host.Services.GetRequiredService<ClickHouseClient>();

    // Create a real BSON document.
    byte[] payload = new BsonDocument
    {
        { "test", true },
        { "message", "binary round-trip" },
        { "createdAtUtc", DateTime.UtcNow }
    }.ToBson();

    var testEvent = new RawEvent
    {
        EventId = Guid.NewGuid(),
        ConnectionId = Guid.NewGuid(),
        SequenceNumber = 1,
        ReceivedAtUtc = DateTime.UtcNow,
        PayloadSize = checked((uint)payload.Length),
        Payload = payload
    };

    // Insert the event.
    await writer.InsertBatchAsync(new[] { testEvent });

    // Read the original binary payload back as hexadecimal.
    var storedResult = await client.ExecuteScalarAsync(
        $"SELECT hex(payload) FROM universalis.raw_events " +
        $"WHERE event_id = toUUID('{testEvent.EventId}') LIMIT 1");

    string? storedHex = storedResult?.ToString();
    string expectedHex = Convert.ToHexString(payload);

    if (!string.Equals(
        storedHex,
        expectedHex,
        StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException(
            "BSON round-trip verification failed.");
    }

    Console.WriteLine("BSON round-trip successful!");
    Console.WriteLine($"Event ID: {testEvent.EventId}");
    Console.WriteLine($"Payload size: {payload.Length} bytes");
    Console.WriteLine("Stored payload matches original payload exactly.");

    return;
}

await host.RunAsync();

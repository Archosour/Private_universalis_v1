using ClickHouse.Driver;
using ClickHouse.Driver.ADO;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using Private_Universalis_v2_Contracts.Events;
using Private_Universalis_v2_Contracts.Universalis;
using Private_Universalis_v2_Ingestion;
using Private_Universalis_v2_Ingestion.Configuration;
using Private_Universalis_v2_Ingestion.Models;
using Private_Universalis_v2_Ingestion.Monitoring;
using Private_Universalis_v2_Ingestion.Processing;
using Private_Universalis_v2_Ingestion.Spooling;
using Private_Universalis_v2_Ingestion.WebSocket;
using Private_Universalis_v2_Storage.Configuration;
using Private_Universalis_v2_Storage.Events;
using Private_Universalis_v2_Storage.Transformation;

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

builder.Services.AddSingleton<SpoolReader>();
builder.Services.AddHostedService<SpoolProcessor>();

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

    byte[] payload = new BsonDocument
    {
        { "test", true },
        { "message", "deduplication retry test" },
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

    // Both calls deliberately use the exact same event and batch.
    var batch = new[] { testEvent };

    await writer.InsertBatchAsync(batch);
    Console.WriteLine("First insert completed.");

    await writer.InsertBatchAsync(batch);
    Console.WriteLine("Second insert (retry) completed.");

    var storedResult = await client.ExecuteScalarAsync(
        $"SELECT count() FROM universalis.raw_events " +
        $"WHERE event_id = toUUID('{testEvent.EventId}')");

    long storedCount = Convert.ToInt64(storedResult);

    Console.WriteLine($"Event ID: {testEvent.EventId}");
    Console.WriteLine($"Matching rows in ClickHouse: {storedCount}");

    if (storedCount != 1)
    {
        throw new InvalidOperationException(
            $"Deduplication test failed. Expected 1 row, found {storedCount}.");
    }

    Console.WriteLine("INSERT DEDUPLICATION TEST PASSED!");

    return;
}


if (args.Contains("--test-spool-processor",
    StringComparer.OrdinalIgnoreCase))
{
    string testDirectory = Path.Combine(
        Path.GetTempPath(),
        "UniversalisSpoolProcessorTest",
        Guid.NewGuid().ToString("N"));

    Directory.CreateDirectory(testDirectory);

    try
    {
        var testEvents = new List<RawEvent>();

        await using (var spoolWriter = new SpoolWriter(
            testDirectory, 256))
        {
            for (int i = 1; i <= 3; i++)
            {
                byte[] payload = new BsonDocument
                {
                    { "test", true },
                    { "recordNumber", i },
                    { "message", "Uncertain insert recovery test" }
                }.ToBson();

                var record = new SpoolRecord
                {
                    EventId = Guid.NewGuid(),
                    ConnectionId = Guid.NewGuid(),
                    SequenceNumber = (ulong)i,
                    ReceivedAtUtc = DateTime.UtcNow,
                    Payload = payload
                };

                await spoolWriter.AppendAsync(record);

                testEvents.Add(new RawEvent
                {
                    EventId = record.EventId,
                    ConnectionId = record.ConnectionId,
                    SequenceNumber = record.SequenceNumber,
                    ReceivedAtUtc = record.ReceivedAtUtc,
                    PayloadSize = checked((uint)payload.Length),
                    Payload = payload
                });
            }
        }

        string[] segments = Directory.GetFiles(
            testDirectory, "*.segment");

        if (segments.Length != 1)
            throw new InvalidOperationException(
                "Expected exactly one spool segment.");

        string checkpointPath = segments[0] + ".checkpoint";

        var writer = host.Services.GetRequiredService<RawEventWriter>();

        // Simulate ClickHouse accepting the batch.
        await writer.InsertBatchAsync(testEvents);

        Console.WriteLine(
            "First insert acknowledged by ClickHouse.");

        // Deliberately do not save a checkpoint.
        // This simulates a crash before checkpoint persistence.
        long checkpointBeforeRestart = 0;

        if (checkpointBeforeRestart != 0)
        {
            throw new InvalidOperationException(
                "Unexpected checkpoint before simulated restart.");
        }

        Console.WriteLine(
            "Simulated crash: checkpoint remains at zero.");

        // Restart the processor. It must retry the exact same batch.
        var processor = new SpoolProcessor(
            Microsoft.Extensions.Options.Options.Create(
                new IngestionOptions
                {
                    SpoolDirectory = testDirectory
                }),
            new SpoolReader(),
            writer,
            host.Services.GetRequiredService<
                Microsoft.Extensions.Logging.ILogger<SpoolProcessor>>());

        await processor.ProcessOneSegmentAsync(segments[0]);

        string eventIds = string.Join(
            ", ",
            testEvents.Select(e => $"toUUID('{e.EventId}')"));

        var result = await host.Services
            .GetRequiredService<ClickHouse.Driver.ClickHouseClient>()
            .ExecuteScalarAsync(
                $"SELECT count() FROM universalis.raw_events " +
                $"WHERE event_id IN ({eventIds})");

        long storedCount = Convert.ToInt64(result);

        Console.WriteLine("Expected records: 3");
        Console.WriteLine($"Stored records: {storedCount}");

        if (storedCount != 3)
            throw new InvalidOperationException(
                $"Deduplication recovery failed. Expected 3 rows, found {storedCount}.");

        Console.WriteLine(
            "UNCERTAIN INSERT RECOVERY TEST PASSED!");
    }
    finally
    {
        if (Directory.Exists(testDirectory))
            Directory.Delete(testDirectory, recursive: true);
    }

    return;
}


if (args.Contains("--test-checkpoint-resume",
    StringComparer.OrdinalIgnoreCase))
{
    string testDirectory = Path.Combine(
        Path.GetTempPath(),
        "UniversalisCheckpointResumeTest",
        Guid.NewGuid().ToString("N"));

    Directory.CreateDirectory(testDirectory);

    try
    {
        var testEvents = new List<RawEvent>();

        // Create a spool segment containing three records.
        await using (var spoolWriter = new SpoolWriter(
            testDirectory, 256))
        {
            for (int i = 1; i <= 3; i++)
            {
                byte[] payload = new BsonDocument
                {
                    { "test", true },
                    { "recordNumber", i },
                    { "message", "Checkpoint resume test" }
                }.ToBson();

                var record = new SpoolRecord
                {
                    EventId = Guid.NewGuid(),
                    ConnectionId = Guid.NewGuid(),
                    SequenceNumber = (ulong)i,
                    ReceivedAtUtc = DateTime.UtcNow,
                    Payload = payload
                };

                await spoolWriter.AppendAsync(record);

                testEvents.Add(new RawEvent
                {
                    EventId = record.EventId,
                    ConnectionId = record.ConnectionId,
                    SequenceNumber = record.SequenceNumber,
                    ReceivedAtUtc = record.ReceivedAtUtc,
                    PayloadSize = checked((uint)payload.Length),
                    Payload = payload
                });
            }
        }

        string[] segments = Directory.GetFiles(
            testDirectory, "*.segment");

        if (segments.Length != 1)
        {
            throw new InvalidOperationException(
                "Expected exactly one spool segment.");
        }

        string checkpointPath = segments[0] + ".checkpoint";

        var writer = host.Services.GetRequiredService<RawEventWriter>();

        // Simulate record 1 having been inserted before the crash.
        await writer.InsertBatchAsync(
            new[] { testEvents[0] });

        Console.WriteLine(
            "First record inserted into ClickHouse.");

        // Save a checkpoint confirming record 1 was processed.
        await SpoolCheckpoint.SaveAsync(
            checkpointPath,
            new SpoolCheckpoint
            {
                SegmentFileName = Path.GetFileName(segments[0]),
                SegmentLength = new FileInfo(segments[0]).Length,
                RecordsProcessed = 1,
                LastEventId = testEvents[0].EventId
            });

        Console.WriteLine(
            "Checkpoint saved at record 1.");

        // Restart the processor.
        var processor = new SpoolProcessor(
            Microsoft.Extensions.Options.Options.Create(
                new IngestionOptions
                {
                    SpoolDirectory = testDirectory
                }),
            new SpoolReader(),
            writer,
            host.Services.GetRequiredService<
                Microsoft.Extensions.Logging.ILogger<SpoolProcessor>>());

        await processor.ProcessOneSegmentAsync(segments[0]);

        // Verify all three records exist exactly once.
        string eventIds = string.Join(
            ", ",
            testEvents.Select(e => $"toUUID('{e.EventId}')"));

        var result = await host.Services
            .GetRequiredService<ClickHouseClient>()
            .ExecuteScalarAsync(
                $"SELECT count() FROM universalis.raw_events " +
                $"WHERE event_id IN ({eventIds})");

        long storedCount = Convert.ToInt64(result);

        Console.WriteLine("Expected records: 3");
        Console.WriteLine($"Stored records: {storedCount}");

        if (storedCount != 3)
        {
            throw new InvalidOperationException(
                $"Checkpoint resume failed. Expected 3 rows, found {storedCount}.");
        }

        Console.WriteLine(
            "CHECKPOINT RESUME TEST PASSED!");
    }
    finally
    {
        if (Directory.Exists(testDirectory))
        {
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    return;
}

if (args.Contains("--test-bson-roundtrip",
    StringComparer.OrdinalIgnoreCase))
{
    var clickHouseClient = host.Services
        .GetRequiredService<ClickHouseClient>();

    const string eventId =
        "e808bd59-69bc-4efc-aaf5-e34792230a76";

    string query = $"""
        SELECT hex(payload)
        FROM universalis.raw_events
        WHERE event_id = toUUID('{eventId}')
        LIMIT 1
        """;

    var result = await clickHouseClient.ExecuteScalarAsync(query);

    string? payloadHex = Convert.ToString(result);

    if (string.IsNullOrWhiteSpace(payloadHex))
    {
        throw new InvalidOperationException(
            "No BSON payload was returned from ClickHouse.");
    }

    byte[] payload = Convert.FromHexString(payloadHex);

    var listingEvent =
        MongoDB.Bson.Serialization.BsonSerializer
            .Deserialize<Root_Listings>(payload);

    Console.WriteLine();
    Console.WriteLine("BSON decoding successful!");
    Console.WriteLine($"Event: {listingEvent.Event}");
    Console.WriteLine($"Item: {listingEvent.Item}");
    Console.WriteLine($"World: {listingEvent.World}");
    Console.WriteLine($"Listings: {listingEvent.Listings?.Count ?? 0}");

    if (listingEvent.Listings is { Count: > 0 })
    {
        var listing = listingEvent.Listings[0];

        Console.WriteLine();
        Console.WriteLine("First listing:");
        Console.WriteLine($"Listing ID: {listing.ListingID}");
        Console.WriteLine($"Price: {listing.PricePerUnit:N0}");
        Console.WriteLine($"Quantity: {listing.Quantity}");
        Console.WriteLine($"Retainer: {listing.RetainerName}");
        Console.WriteLine($"HQ: {listing.HQ}");
    }

    return;
}



if (args.Contains("--test-market-transformer",
    StringComparer.OrdinalIgnoreCase))
{
    var clickHouseClient = host.Services
        .GetRequiredService<ClickHouseClient>();

    var transformer = new MarketEventTransformer();

    const string sql = """
        SELECT
            event_id,
            connection_id,
            sequence_number,
            received_at,
            payload_size,
            hex(payload) AS payload_hex
        FROM universalis.raw_events
        WHERE
            substring(payload, 6, 5) = 'event'
            AND
            (
                position(payload, 'listings/add') > 0
                OR position(payload, 'sales/add') > 0
            )
        ORDER BY received_at DESC
        LIMIT 1000
        """;

    var rows = new List<RawEvent>();

    await using (var reader = await clickHouseClient
        .ExecuteReaderAsync(sql))
    {
        while (await reader.ReadAsync())
        {
            rows.Add(new RawEvent
            {
                EventId = reader.GetGuid(0),
                ConnectionId = reader.GetGuid(1),
                SequenceNumber = reader.GetFieldValue<ulong>(2),
                ReceivedAtUtc = DateTime.SpecifyKind(
                    reader.GetDateTime(3),
                    DateTimeKind.Utc),
                PayloadSize = Convert.ToUInt32(reader.GetValue(4)),
                Payload = Convert.FromHexString(
                    reader.GetString(5))
            });
        }
    }

    var listingMessages = 0;
    var saleMessages = 0;
    var listingRecords = 0;
    var saleRecords = 0;
    var errors = 0;

    foreach (var rawEvent in rows)
    {
        try
        {
            var transformed = transformer.Transform(rawEvent);

            if (transformed.Listings.Count > 0)
            {
                listingMessages++;
                listingRecords += transformed.Listings.Count;
            }

            if (transformed.Sales.Count > 0)
            {
                saleMessages++;
                saleRecords += transformed.Sales.Count;
            }
        }
        catch (Exception exception)
        {
            errors++;
            Console.WriteLine(
                $"Transformation error: {exception.Message}");
        }
    }

    Console.WriteLine();
    Console.WriteLine("Market transformer test");
    Console.WriteLine("-----------------------");
    Console.WriteLine($"Messages retrieved: {rows.Count}");
    Console.WriteLine($"Listing messages: {listingMessages}");
    Console.WriteLine($"Listing records: {listingRecords}");
    Console.WriteLine($"Sale messages: {saleMessages}");
    Console.WriteLine($"Sale records: {saleRecords}");
    Console.WriteLine($"Errors: {errors}");

    return;
}


await host.RunAsync();

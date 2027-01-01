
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
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

// Configure persistent application logging.
string logDirectory = @"D:\Private Universalis\Logs";

builder.Logging.ClearProviders();

builder.Services.AddSerilog((services, loggerConfiguration) =>
{
    loggerConfiguration
        .MinimumLevel.Information()
        .Enrich.FromLogContext()
        .WriteTo.Console(
            outputTemplate:
            "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
        .WriteTo.File(
            path: Path.Combine(logDirectory, "ingestion-.log"),
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 30,
            shared: true,
            outputTemplate:
            "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}");
});

builder.Services.Configure<IngestionOptions>(
    builder.Configuration.GetSection(IngestionOptions.SectionName));

// ------------------------------------------------------------
// Configuration
// ------------------------------------------------------------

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

// ------------------------------------------------------------
// Spool and WebSocket services
// ------------------------------------------------------------

// Register the spool writer.
builder.Services.AddSingleton<SpoolWriter>(_ =>
    new SpoolWriter(
        ingestionOptions.SpoolDirectory,
        ingestionOptions.MaxSegmentSizeMB));

// Register the WebSocket receiver.
builder.Services.AddSingleton<WebSocketReceiver>();

builder.Services.AddSingleton<
    IUniversalisWebSocketFactory,
    ClientWebSocketFactory>();

// ------------------------------------------------------------
// Monitoring
// ------------------------------------------------------------

builder.Services.AddSingleton<IngestionMetrics>();

// Register the monitor first.
// Hosted services are stopped in reverse registration order.
builder.Services.AddHostedService<IngestionMonitor>();
builder.Services.AddHostedService<DiskSpaceMonitor>();

// ------------------------------------------------------------
// ClickHouse
// ------------------------------------------------------------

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

// ------------------------------------------------------------
// Event writers and spool processing
// ------------------------------------------------------------

builder.Services.AddSingleton<RawEventWriter>();
builder.Services.AddSingleton<ListingEventWriter>();
builder.Services.AddSingleton<SaleEventWriter>();

builder.Services.AddSingleton<SpoolReader>();

// Register SpoolProcessor as a singleton.
// Both the hosted service and shutdown coordinator
// must use this exact same instance.
builder.Services.AddSingleton<SpoolProcessor>();

// Register the singleton instance as a hosted service.
builder.Services.AddHostedService<SpoolProcessor>(
    serviceProvider =>
        serviceProvider.GetRequiredService<SpoolProcessor>());

// ------------------------------------------------------------
// Host shutdown configuration
// ------------------------------------------------------------

builder.Services.Configure<HostOptions>(options =>
{
    options.ShutdownTimeout = TimeSpan.FromMinutes(6);
});

// ------------------------------------------------------------
// Shutdown coordinator and WebSocket worker
// ------------------------------------------------------------

// The coordinator must be registered AFTER SpoolProcessor
// and BEFORE Worker.
//
// Hosted services stop in reverse registration order.
//
// Shutdown order:
// 1. Worker stops receiving WebSocket messages.
// 2. Coordinator closes the spool writer.
// 3. Coordinator drains the spool processor.
// 4. SpoolProcessor stops.
// 5. IngestionMonitor stops.

builder.Services.AddHostedService<IngestionShutdownCoordinator>();

// Register Worker LAST.
// It will therefore stop FIRST.
builder.Services.AddHostedService<Worker>();

// ------------------------------------------------------------
// Build host
// ------------------------------------------------------------

var host = builder.Build();

// ------------------------------------------------------------
// Diagnostic test: ClickHouse connection
// ------------------------------------------------------------

if (args.Contains("--test-clickhouse", StringComparer.OrdinalIgnoreCase))
{
    var clickHouseClient = host.Services
        .GetRequiredService<ClickHouseClient>();

    var result = await clickHouseClient.ExecuteScalarAsync("SELECT 1");

    Console.WriteLine($"ClickHouse connection successful. Result: {result}");

    return;
}

// ------------------------------------------------------------
// Diagnostic test: raw insert deduplication
// ------------------------------------------------------------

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

// ------------------------------------------------------------
// Diagnostic test: uncertain raw insert recovery
// ------------------------------------------------------------

if (args.Contains("--test-uncertain-insert",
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
        var metrics = new IngestionMetrics();
        var processor = new SpoolProcessor(
            Microsoft.Extensions.Options.Options.Create(
                new IngestionOptions
                {
                    SpoolDirectory = testDirectory
                }),
            new SpoolReader(),
            writer,
            host.Services.GetRequiredService<ListingEventWriter>(),
            host.Services.GetRequiredService<SaleEventWriter>(),
            metrics,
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

// ------------------------------------------------------------
// Diagnostic test: checkpoint resume
// ------------------------------------------------------------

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
        var metrics = new IngestionMetrics();
        var processor = new SpoolProcessor(
            Microsoft.Extensions.Options.Options.Create(
                new IngestionOptions
                {
                    SpoolDirectory = testDirectory
                }),
            new SpoolReader(),
            writer,
            host.Services.GetRequiredService<ListingEventWriter>(),
            host.Services.GetRequiredService<SaleEventWriter>(),
            metrics,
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

// ------------------------------------------------------------
// Diagnostic test: BSON roundtrip
// ------------------------------------------------------------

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

// ------------------------------------------------------------
// Diagnostic test: market transformer
// ------------------------------------------------------------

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

// ------------------------------------------------------------
// Diagnostic test: structured replay
// ------------------------------------------------------------

if (args.Contains("--test-structured-replay",
    StringComparer.OrdinalIgnoreCase))
{
    var clickHouseClient = host.Services
        .GetRequiredService<ClickHouseClient>();

    var transformer = new MarketEventTransformer();

    var listingWriter = host.Services
        .GetRequiredService<ListingEventWriter>();

    var saleWriter = host.Services
        .GetRequiredService<SaleEventWriter>();

    const string sql = """
        SELECT
            event_id,
            connection_id,
            sequence_number,
            received_at,
            payload_size,
            hex(payload) AS payload_hex
        FROM universalis.raw_events
        WHERE substring(payload, 6, 5) = 'event'
          AND
          (
              position(payload, 'listings/add') > 0
              OR position(payload, 'listings/remove') > 0
              OR position(payload, 'sales/add') > 0
          )
        ORDER BY received_at DESC
        LIMIT 1000
        """;

    var rawEvents = new List<RawEvent>();

    await using (var reader = await clickHouseClient
        .ExecuteReaderAsync(sql))
    {
        while (await reader.ReadAsync())
        {
            rawEvents.Add(new RawEvent
            {
                EventId = reader.GetGuid(0),
                ConnectionId = reader.GetGuid(1),
                SequenceNumber = reader.GetFieldValue<ulong>(2),
                ReceivedAtUtc = DateTime.SpecifyKind(
                    reader.GetDateTime(3),
                    DateTimeKind.Utc),
                PayloadSize = Convert.ToUInt32(reader.GetValue(4)),
                Payload = Convert.FromHexString(reader.GetString(5))
            });
        }
    }

    var listings = new List<TransformedListingEvent>();
    var sales = new List<TransformedSaleEvent>();

    foreach (var rawEvent in rawEvents)
    {
        var transformed = transformer.Transform(rawEvent);

        listings.AddRange(transformed.Listings);
        sales.AddRange(transformed.Sales);
    }

    Console.WriteLine();
    Console.WriteLine("Structured replay test");
    Console.WriteLine("----------------------");
    Console.WriteLine($"Raw messages: {rawEvents.Count}");
    Console.WriteLine($"Listing records: {listings.Count}");
    Console.WriteLine($"Sale records: {sales.Count}");

    // First insertion.
    Console.WriteLine();
    Console.WriteLine("Attempt 1: inserting batches.");

    await listingWriter.InsertBatchAsync(listings);
    await saleWriter.InsertBatchAsync(sales);

    Console.WriteLine("First insertion acknowledged.");

    // Second insertion: deliberately replay the exact same objects.
    Console.WriteLine();
    Console.WriteLine("Attempt 2: replaying identical batches.");

    await listingWriter.InsertBatchAsync(listings);
    await saleWriter.InsertBatchAsync(sales);

    Console.WriteLine("Second insertion acknowledged.");

    // Verify that every source event/record combination
    // appears only once in the destination tables.
    var eventIds = rawEvents
        .Select(e => $"toUUID('{e.EventId}')")
        .ToArray();

    string eventIdList = string.Join(", ", eventIds);

    var listingCount = await clickHouseClient.ExecuteScalarAsync(
        $"""
        SELECT count()
        FROM universalis.listing_events
        WHERE event_id IN ({eventIdList})
        """);

    var saleCount = await clickHouseClient.ExecuteScalarAsync(
        $"""
        SELECT count()
        FROM universalis.sale_events
        WHERE event_id IN ({eventIdList})
        """);

    long actualListings = Convert.ToInt64(listingCount);
    long actualSales = Convert.ToInt64(saleCount);

    Console.WriteLine();
    Console.WriteLine("Replay verification");
    Console.WriteLine("-------------------");
    Console.WriteLine($"Expected listing rows: {listings.Count}");
    Console.WriteLine($"Actual listing rows: {actualListings}");
    Console.WriteLine($"Expected sale rows: {sales.Count}");
    Console.WriteLine($"Actual sale rows: {actualSales}");

    if (actualListings != listings.Count ||
        actualSales != sales.Count)
    {
        throw new InvalidOperationException(
            "Structured replay test failed. " +
            "The stored row counts do not match the expected counts.");
    }

    Console.WriteLine();
    Console.WriteLine("STRUCTURED REPLAY TEST PASSED!");

    return;
}

// ------------------------------------------------------------
// Diagnostic test: structured writers
// ------------------------------------------------------------

if (args.Contains("--test-structured-writers",
    StringComparer.OrdinalIgnoreCase))
{
    var clickHouseClient = host.Services
        .GetRequiredService<ClickHouseClient>();

    var transformer = new MarketEventTransformer();

    var listingWriter = host.Services
        .GetRequiredService<ListingEventWriter>();

    var saleWriter = host.Services
        .GetRequiredService<SaleEventWriter>();

    const string sql = """
        SELECT
            event_id,
            connection_id,
            sequence_number,
            received_at,
            payload_size,
            hex(payload) AS payload_hex
        FROM universalis.raw_events
        WHERE substring(payload, 6, 5) = 'event'
          AND
          (
              position(payload, 'listings/add') > 0
              OR position(payload, 'listings/remove') > 0
              OR position(payload, 'sales/add') > 0
          )
        ORDER BY received_at DESC
        LIMIT 1000
        """;

    var rawEvents = new List<RawEvent>();

    await using (var reader = await clickHouseClient
        .ExecuteReaderAsync(sql))
    {
        while (await reader.ReadAsync())
        {
            rawEvents.Add(new RawEvent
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

    var listings = new List<TransformedListingEvent>();
    var sales = new List<TransformedSaleEvent>();

    foreach (var rawEvent in rawEvents)
    {
        var transformed = transformer.Transform(rawEvent);

        listings.AddRange(transformed.Listings);
        sales.AddRange(transformed.Sales);
    }

    Console.WriteLine($"Raw messages: {rawEvents.Count}");
    Console.WriteLine($"Listing records prepared: {listings.Count}");
    Console.WriteLine($"Sale records prepared: {sales.Count}");

    await listingWriter.InsertBatchAsync(listings);
    Console.WriteLine("Listing batch inserted.");

    await saleWriter.InsertBatchAsync(sales);
    Console.WriteLine("Sale batch inserted.");

    var listingCount = await clickHouseClient.ExecuteScalarAsync(
        "SELECT count() FROM universalis.listing_events");

    var saleCount = await clickHouseClient.ExecuteScalarAsync(
        "SELECT count() FROM universalis.sale_events");

    var listingsWithMateria = await clickHouseClient.ExecuteScalarAsync(
        "SELECT countIf(notEmpty(materia)) FROM universalis.listing_events");

    Console.WriteLine();
    Console.WriteLine("Structured writer test");
    Console.WriteLine("----------------------");
    Console.WriteLine($"Listing rows in ClickHouse: {listingCount}");
    Console.WriteLine($"Sale rows in ClickHouse: {saleCount}");
    Console.WriteLine($"Listings with materia: {listingsWithMateria}");

    return;
}

// ------------------------------------------------------------
// Diagnostic test: structured uncertain insert
// ------------------------------------------------------------

if (args.Contains("--test-structured-uncertain-insert",
    StringComparer.OrdinalIgnoreCase))
{
    var client = host.Services.GetRequiredService<ClickHouseClient>();
    var rawWriter = host.Services.GetRequiredService<RawEventWriter>();
    var listingWriter = host.Services.GetRequiredService<ListingEventWriter>();
    var saleWriter = host.Services.GetRequiredService<SaleEventWriter>();
    var spoolReader = host.Services.GetRequiredService<SpoolReader>();

    string testDirectory = Path.Combine(
        Path.GetTempPath(),
        "UniversalisStructuredUncertainInsert",
        Guid.NewGuid().ToString("N"));

    Directory.CreateDirectory(testDirectory);

    try
    {
        // Retrieve ten real market messages from ClickHouse.
        const string sql = """
            SELECT
                event_id,
                connection_id,
                sequence_number,
                received_at,
                payload_size,
                hex(payload) AS payload_hex
            FROM universalis.raw_events
            WHERE substring(payload, 6, 5) = 'event'
              AND
              (
                  position(payload, 'listings/add') > 0
                  OR position(payload, 'listings/remove') > 0
                  OR position(payload, 'sales/add') > 0
              )
            ORDER BY received_at DESC
            LIMIT 10
            """;

        var sourceEvents = new List<RawEvent>();

        await using (var reader = await client.ExecuteReaderAsync(sql))
        {
            while (await reader.ReadAsync())
            {
                sourceEvents.Add(new RawEvent
                {
                    EventId = reader.GetGuid(0),
                    ConnectionId = reader.GetGuid(1),
                    SequenceNumber = reader.GetFieldValue<ulong>(2),
                    ReceivedAtUtc = DateTime.SpecifyKind(
                        reader.GetDateTime(3),
                        DateTimeKind.Utc),
                    PayloadSize = Convert.ToUInt32(reader.GetValue(4)),
                    Payload = Convert.FromHexString(reader.GetString(5))
                });
            }
        }

        if (sourceEvents.Count != 10)
        {
            throw new InvalidOperationException(
                $"Expected 10 source events, found {sourceEvents.Count}.");
        }

        Console.WriteLine(
            $"Retrieved {sourceEvents.Count} source messages.");

        // Give every copied message a fresh EventId.
        // This isolates the test from existing production records.
        var testEvents = sourceEvents
            .Select(source => new RawEvent
            {
                EventId = Guid.NewGuid(),
                ConnectionId = source.ConnectionId,
                SequenceNumber = source.SequenceNumber,
                ReceivedAtUtc = DateTime.UtcNow,
                PayloadSize = source.PayloadSize,
                Payload = source.Payload
            })
            .ToList();

        Console.WriteLine(
            "Generated 10 fresh event IDs for the test.");

        // Create a temporary spool segment using the fresh IDs.
        await using (var spoolWriter = new SpoolWriter(
            testDirectory, 256))
        {
            foreach (var item in testEvents)
            {
                await spoolWriter.AppendAsync(new SpoolRecord
                {
                    EventId = item.EventId,
                    ConnectionId = item.ConnectionId,
                    SequenceNumber = item.SequenceNumber,
                    ReceivedAtUtc = item.ReceivedAtUtc,
                    Payload = item.Payload
                });
            }
        }

        string[] segments = Directory.GetFiles(
            testDirectory, "*.segment");

        if (segments.Length != 1)
        {
            throw new InvalidOperationException(
                $"Expected exactly one spool segment, found {segments.Length}.");
        }

        // Transform the copied messages.
        var transformer = new MarketEventTransformer();

        var listings = new List<TransformedListingEvent>();
        var sales = new List<TransformedSaleEvent>();

        foreach (var item in testEvents)
        {
            var transformed = transformer.Transform(item);

            listings.AddRange(transformed.Listings);
            sales.AddRange(transformed.Sales);
        }

        Console.WriteLine(
            $"Listing records prepared: {listings.Count}");

        Console.WriteLine(
            $"Sale records prepared: {sales.Count}");

        if (listings.Count == 0 && sales.Count == 0)
        {
            throw new InvalidOperationException(
                "The selected messages produced no structured records. " +
                "Choose another source sample.");
        }

        // First attempt: insert all three batches.
        // Deliberately do not save a checkpoint.
        await rawWriter.InsertBatchAsync(testEvents);
        await listingWriter.InsertBatchAsync(listings);
        await saleWriter.InsertBatchAsync(sales);

        Console.WriteLine();
        Console.WriteLine(
            "First insertion acknowledged by ClickHouse.");

        Console.WriteLine(
            "Simulated crash: checkpoint was not saved.");

        // Simulate restart: the processor must replay the segment.
        var metrics = new IngestionMetrics();
        var processor = new SpoolProcessor(
            Microsoft.Extensions.Options.Options.Create(
                new IngestionOptions
                {
                    SpoolDirectory = testDirectory
                }),
            spoolReader,
            rawWriter,
            listingWriter,
            saleWriter,
            metrics,
            host.Services.GetRequiredService<
                Microsoft.Extensions.Logging.ILogger<SpoolProcessor>>());

        await processor.ProcessOneSegmentAsync(segments[0]);

        Console.WriteLine();
        Console.WriteLine("Replay completed.");

        // Build a filter using only the fresh test IDs.
        string eventIdList = string.Join(
            ", ",
            testEvents.Select(e => $"toUUID('{e.EventId}')"));

        // Verify raw messages and distinct event IDs.
        var rawResult = await client.ExecuteScalarAsync(
            $"""
            SELECT
                count()
            FROM universalis.raw_events
            WHERE event_id IN ({eventIdList})
            """);

        var rawUniqueResult = await client.ExecuteScalarAsync(
            $"""
            SELECT
                uniqExact(event_id)
            FROM universalis.raw_events
            WHERE event_id IN ({eventIdList})
            """);

        // Verify listing records and distinct event/record combinations.
        var listingResult = await client.ExecuteScalarAsync(
            $"""
            SELECT count()
            FROM universalis.listing_events
            WHERE event_id IN ({eventIdList})
            """);

        var listingUniqueResult = await client.ExecuteScalarAsync(
            $"""
            SELECT uniqExact(tuple(event_id, record_index))
            FROM universalis.listing_events
            WHERE event_id IN ({eventIdList})
            """);

        // Verify sale records and distinct event/record combinations.
        var saleResult = await client.ExecuteScalarAsync(
            $"""
            SELECT count()
            FROM universalis.sale_events
            WHERE event_id IN ({eventIdList})
            """);

        var saleUniqueResult = await client.ExecuteScalarAsync(
            $"""
            SELECT uniqExact(tuple(event_id, record_index))
            FROM universalis.sale_events
            WHERE event_id IN ({eventIdList})
            """);

        long actualRaw = Convert.ToInt64(rawResult);
        long uniqueRaw = Convert.ToInt64(rawUniqueResult);

        long actualListings = Convert.ToInt64(listingResult);
        long uniqueListings = Convert.ToInt64(listingUniqueResult);

        long actualSales = Convert.ToInt64(saleResult);
        long uniqueSales = Convert.ToInt64(saleUniqueResult);

        Console.WriteLine();
        Console.WriteLine("Clean structured uncertain-insert verification");
        Console.WriteLine("------------------------------------------------");

        Console.WriteLine(
            $"Raw messages: expected {testEvents.Count}, " +
            $"actual {actualRaw}, unique {uniqueRaw}");

        Console.WriteLine(
            $"Listing records: expected {listings.Count}, " +
            $"actual {actualListings}, unique {uniqueListings}");

        Console.WriteLine(
            $"Sale records: expected {sales.Count}, " +
            $"actual {actualSales}, unique {uniqueSales}");

        bool passed =
            actualRaw == testEvents.Count &&
            uniqueRaw == testEvents.Count &&
            actualListings == listings.Count &&
            uniqueListings == listings.Count &&
            actualSales == sales.Count &&
            uniqueSales == sales.Count;

        if (!passed)
        {
            throw new InvalidOperationException(
                "Clean uncertain-insert test failed. " +
                "One or more tables contain missing or duplicate records.");
        }

        Console.WriteLine();
        Console.WriteLine(
            "CLEAN STRUCTURED UNCERTAIN-INSERT TEST PASSED!");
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

// ------------------------------------------------------------
// Spool recovery
// ------------------------------------------------------------

// Recover interrupted spool segments before ingestion starts.
// This must happen before the hosted services are started.

var recovery = new SpoolRecovery(
    host.Services.GetRequiredService<ILogger<SpoolRecovery>>());

var recoveryResults = await recovery.RecoverDirectoryAsync(
    ingestionOptions.SpoolDirectory);

foreach (var result in recoveryResults)
{
    Console.WriteLine(
        $"Recovered {result.RecordsRecovered} records from " +
        $"{Path.GetFileName(result.FilePath)}. " +
        $"Removed {result.BytesRemoved} incomplete bytes.");
}

// ------------------------------------------------------------
// Start ingestion
// ------------------------------------------------------------

await host.RunAsync();

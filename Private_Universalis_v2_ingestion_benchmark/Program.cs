using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using Private_Universalis_v2_Ingestion.Models;
using Private_Universalis_v2_Ingestion.Spooling;
using System.Diagnostics;

const int DurationMinutes = 10;
const int SegmentSizeMB = 256;
int MessageCount = 0;

TimeSpan benchmarkDuration =
    TimeSpan.FromMinutes(DurationMinutes);

string spoolDirectory = Path.Combine(
    "D:\\Private Universalis\\Spool_benchmark",
    Guid.NewGuid().ToString("N"));

Directory.CreateDirectory(spoolDirectory);

Guid connectionId = Guid.NewGuid();

long totalPayloadBytes = 0;
long totalMarketRecords = 0;

var latencies = new List<double>();

Console.WriteLine("Universalis Spool Benchmark");
Console.WriteLine("---------------------------");
Console.WriteLine($"Duration:              {DurationMinutes} minutes");
Console.WriteLine($"Segment size:          {SegmentSizeMB} MB");
Console.WriteLine($"Spool directory:       {spoolDirectory}");
Console.WriteLine();
Console.WriteLine("Starting benchmark...");

using Process process = Process.GetCurrentProcess();

TimeSpan cpuBefore = process.TotalProcessorTime;
var stopwatch = Stopwatch.StartNew();

await using (var writer = new SpoolWriter(
    spoolDirectory,
    SegmentSizeMB))
{
    var benchmarkTimer = Stopwatch.StartNew();
    int messageNumber = 0;

    while (benchmarkTimer.Elapsed < benchmarkDuration)
    {
        int recordsPerMessage = messageNumber % 3 switch
        {
            0 => 2,
            1 => 5,
            _ => 10
        };

        byte[] payload = CreatePayload(
            messageNumber,
            recordsPerMessage);

        var record = new SpoolRecord
        {
            EventId = Guid.NewGuid(),
            ConnectionId = connectionId,
            SequenceNumber = (ulong)messageNumber,
            ReceivedAtUtc = DateTime.UtcNow,
            Payload = payload
        };

        long start = Stopwatch.GetTimestamp();

        await writer.AppendAsync(record);

        latencies.Add(
            Stopwatch.GetElapsedTime(start).TotalMilliseconds);

        totalPayloadBytes += payload.Length;
        totalMarketRecords += recordsPerMessage;

        messageNumber++;
    }

    MessageCount = messageNumber;
}

stopwatch.Stop();


Console.WriteLine();
Console.WriteLine("Starting read-back verification...");

var reader = new SpoolReader();

string[] segmentFiles = Directory.GetFiles(
    spoolDirectory, "*.segment");

long recoveredMessages = 0;
long recoveredPayloadBytes = 0;

var seenSequences = new bool[MessageCount];

foreach (string segmentFile in segmentFiles)
{
    Console.WriteLine($"Reading: {Path.GetFileName(segmentFile)}");

    await foreach (SpoolRecord recovered in
        reader.ReadFileAsync(segmentFile))
    {
        // Check that every record belongs to this benchmark run.
        if (recovered.ConnectionId != connectionId)
        {
            throw new InvalidDataException(
                "Unexpected connection ID found in spool.");
        }

        // Check sequence number range.
        if (recovered.SequenceNumber >= (ulong)MessageCount)
        {
            throw new InvalidDataException(
                $"Unexpected sequence number: {recovered.SequenceNumber}");
        }

        int sequenceIndex = (int)recovered.SequenceNumber;

        // Detect duplicate records.
        if (seenSequences[sequenceIndex])
        {
            throw new InvalidDataException(
                $"Duplicate sequence number: {recovered.SequenceNumber}");
        }

        seenSequences[sequenceIndex] = true;

        recoveredMessages++;
        recoveredPayloadBytes += recovered.Payload.Length;
    }
}

long missingMessages = seenSequences.LongCount(
    sequence => !sequence);

Console.WriteLine();
Console.WriteLine("========== READ-BACK VERIFICATION ==========");
Console.WriteLine($"Segment files read:       {segmentFiles.Length:N0}");
Console.WriteLine($"Messages written:         {MessageCount:N0}");
Console.WriteLine($"Messages recovered:       {recoveredMessages:N0}");
Console.WriteLine($"Missing messages:         {missingMessages:N0}");
Console.WriteLine($"Payload bytes recovered:  {recoveredPayloadBytes:N0}");

if (recoveredMessages != MessageCount || missingMessages != 0)
{
    throw new InvalidDataException(
        "Spool read-back verification failed.");
}

Console.WriteLine("Checksum validation:       PASSED");
Console.WriteLine("Sequence validation:      PASSED");
Console.WriteLine("Connection validation:    PASSED");
Console.WriteLine("=============================================");


TimeSpan cpuAfter = process.TotalProcessorTime;
process.Refresh();

double[] sortedLatencies = latencies.Order().ToArray();

double elapsedSeconds = stopwatch.Elapsed.TotalSeconds;
double messagesPerSecond = MessageCount / elapsedSeconds;
double recordsPerSecond = totalMarketRecords / elapsedSeconds;
double megabytesPerSecond =
    totalPayloadBytes / 1024d / 1024d / elapsedSeconds;

long segmentBytes = Directory
    .GetFiles(spoolDirectory, "*.segment")
    .Sum(path => new FileInfo(path).Length);

int segmentCount = Directory
    .GetFiles(spoolDirectory, "*.segment")
    .Length;

Console.WriteLine();
Console.WriteLine("========== RESULTS ==========");
Console.WriteLine($"Elapsed time:          {elapsedSeconds:N2} seconds");
Console.WriteLine($"Messages written:      {MessageCount:N0}");
Console.WriteLine($"Market records:        {totalMarketRecords:N0}");
Console.WriteLine($"Messages per second:   {messagesPerSecond:N2}");
Console.WriteLine($"Records per second:    {recordsPerSecond:N2}");
Console.WriteLine($"Payload throughput:    {megabytesPerSecond:N2} MB/s");
Console.WriteLine($"Average message size:  {totalPayloadBytes / (double)MessageCount:N2} bytes");
Console.WriteLine();
Console.WriteLine("Write latency:");
Console.WriteLine($"Average:               {sortedLatencies.Average():N3} ms");
Console.WriteLine($"P50:                   {Percentile(sortedLatencies, 0.50):N3} ms");
Console.WriteLine($"P95:                   {Percentile(sortedLatencies, 0.95):N3} ms");
Console.WriteLine($"P99:                   {Percentile(sortedLatencies, 0.99):N3} ms");
Console.WriteLine();
Console.WriteLine("Disk usage:");
Console.WriteLine($"Segments created:      {segmentCount:N0}");
Console.WriteLine($"Segment data:          {segmentBytes / 1024d / 1024d:N2} MB");
Console.WriteLine();
Console.WriteLine("Process usage:");
Console.WriteLine($"CPU time:              {(cpuAfter - cpuBefore).TotalSeconds:N2} seconds");
Console.WriteLine($"Working set:           {process.WorkingSet64 / 1024d / 1024d:N2} MB");
Console.WriteLine("=============================");

await RunRecoveryTestsAsync(
    Path.Combine(spoolDirectory, "RecoveryTests"));

Console.WriteLine();
Console.WriteLine("Benchmark files have been retained for inspection.");

static byte[] CreatePayload(int messageNumber, int recordCount)
{
    var records = new BsonArray();

    for (int i = 0; i < recordCount; i++)
    {
        records.Add(new BsonDocument
        {
            { "listingID", Guid.NewGuid().ToString("N") },
            { "pricePerUnit", 1000 + (messageNumber % 500) },
            { "quantity", 1 + (i % 10) },
            { "hq", i % 2 == 0 },
            { "retainerName", $"Retainer_{i}" },
            { "lastReviewTime", DateTimeOffset.UtcNow.ToUnixTimeSeconds() }
        });
    }

    var document = new BsonDocument
    {
        { "event", "listings/add" },
        { "item", 12345 },
        { "world", 36 },
        { "listings", records }
    };

    return document.ToBson();
}

static double Percentile(double[] sortedValues, double percentile)
{
    int index = (int)Math.Ceiling(
        percentile * sortedValues.Length) - 1;

    index = Math.Clamp(index, 0, sortedValues.Length - 1);

    return sortedValues[index];
}


static async Task RunRecoveryTestsAsync(string rootDirectory)
{
    Directory.CreateDirectory(rootDirectory);

    Console.WriteLine();
    Console.WriteLine("========== CRASH RECOVERY TESTS ==========");

    await RunIncompleteTailTestAsync(
        Path.Combine(rootDirectory, "IncompleteHeader"),
        20,
        "Incomplete header");

    await RunIncompleteTailTestAsync(
        Path.Combine(rootDirectory, "IncompletePayload"),
        62 + 10,
        "Incomplete payload");

    await RunCorruptedPayloadTestAsync(
        Path.Combine(rootDirectory, "CorruptedPayload"));

    Console.WriteLine("===========================================");
}

static async Task RunIncompleteTailTestAsync(
    string directory,
    int partialRecordLength,
    string testName)
{
    Directory.CreateDirectory(directory);

    Guid connectionId = Guid.NewGuid();

    string openFile = await CreateOpenSegmentWithThreeRecordsAsync(
        directory,
        connectionId);

    byte[] stagedRecord = await CreateStagedRecordAsync(
        Path.Combine(directory, "Staging"),
        connectionId);

    if (partialRecordLength >= stagedRecord.Length)
        throw new InvalidOperationException(
            "Partial record length exceeds staged record length.");

    await AppendBytesAsync(
        openFile,
        stagedRecord,
        partialRecordLength);

    var recovery = new SpoolRecovery(
        NullLogger<SpoolRecovery>.Instance);

    IReadOnlyList<SpoolRecoveryResult> results =
        await recovery.RecoverDirectoryAsync(directory);

    if (results.Count != 1)
        throw new InvalidDataException(
            $"{testName}: Expected one recovered file.");

    SpoolRecoveryResult result = results[0];

    if (result.RecordsRecovered != 3 ||
        !result.IncompleteTailRemoved)
    {
        throw new InvalidDataException(
            $"{testName}: Unexpected recovery result.");
    }

    var reader = new SpoolReader();

    int recoveredCount = 0;

    await foreach (SpoolRecord record in
        reader.ReadFileAsync(result.FilePath))
    {
        if (record.ConnectionId != connectionId)
            throw new InvalidDataException(
                $"{testName}: Connection ID mismatch.");

        recoveredCount++;
    }

    if (recoveredCount != 3)
        throw new InvalidDataException(
            $"{testName}: Expected 3 readable records.");

    if (!File.Exists(result.FilePath) ||
        File.Exists(openFile))
    {
        throw new InvalidDataException(
            $"{testName}: Segment was not finalized correctly.");
    }

    Console.WriteLine();
    Console.WriteLine($"{testName}: PASSED");
    Console.WriteLine($"  Records recovered: {result.RecordsRecovered}");
    Console.WriteLine($"  Bytes removed:     {result.BytesRemoved}");
    Console.WriteLine($"  Read-back count:   {recoveredCount}");
}

static async Task RunCorruptedPayloadTestAsync(string directory)
{
    Directory.CreateDirectory(directory);

    Guid connectionId = Guid.NewGuid();

    string openFile = await CreateOpenSegmentWithThreeRecordsAsync(
        directory,
        connectionId);

    byte[] stagedRecord = await CreateStagedRecordAsync(
        Path.Combine(directory, "Staging"),
        connectionId);

    // Change the final payload byte without updating its checksum.
    stagedRecord[^1] ^= 0xFF;

    await AppendBytesAsync(
        openFile,
        stagedRecord,
        stagedRecord.Length);

    var recovery = new SpoolRecovery(
        NullLogger<SpoolRecovery>.Instance);

    bool rejected = false;

    try
    {
        await recovery.RecoverDirectoryAsync(directory);
    }
    catch (InvalidDataException)
    {
        rejected = true;
    }

    if (!rejected)
        throw new InvalidDataException(
            "Corrupted payload was not rejected.");

    if (!File.Exists(openFile))
        throw new InvalidDataException(
            "Corrupted .open file was not preserved.");

    string[] completedFiles =
        Directory.GetFiles(directory, "*.segment");

    if (completedFiles.Length != 0)
        throw new InvalidDataException(
            "Corrupted file was incorrectly finalized.");

    Console.WriteLine();
    Console.WriteLine("Corrupted payload: PASSED");
    Console.WriteLine("  Invalid checksum rejected.");
    Console.WriteLine("  Original .open file preserved.");
}

static async Task<string> CreateOpenSegmentWithThreeRecordsAsync(
    string directory,
    Guid connectionId)
{
    await using (var writer = new SpoolWriter(directory, 256))
    {
        for (int i = 0; i < 3; i++)
        {
            var record = new SpoolRecord
            {
                EventId = Guid.NewGuid(),
                ConnectionId = connectionId,
                SequenceNumber = (ulong)i,
                ReceivedAtUtc = DateTime.UtcNow,
                Payload = CreatePayload(i, 5)
            };

            await writer.AppendAsync(record);
        }
    }

    string[] segmentFiles =
        Directory.GetFiles(directory, "*.segment");

    if (segmentFiles.Length != 1)
        throw new InvalidDataException(
            "Expected exactly one completed test segment.");

    string openFile = Path.ChangeExtension(
        segmentFiles[0], ".open");

    File.Move(segmentFiles[0], openFile);

    return openFile;
}

static async Task<byte[]> CreateStagedRecordAsync(
    string directory,
    Guid connectionId)
{
    Directory.CreateDirectory(directory);

    await using (var writer = new SpoolWriter(directory, 256))
    {
        var record = new SpoolRecord
        {
            EventId = Guid.NewGuid(),
            ConnectionId = connectionId,
            SequenceNumber = 99,
            ReceivedAtUtc = DateTime.UtcNow,
            Payload = CreatePayload(99, 5)
        };

        await writer.AppendAsync(record);
    }

    string[] files =
        Directory.GetFiles(directory, "*.segment");

    if (files.Length != 1)
        throw new InvalidDataException(
            "Expected exactly one staged record file.");

    return await File.ReadAllBytesAsync(files[0]);
}

static async Task AppendBytesAsync(
    string filePath,
    byte[] source,
    int count)
{
    await using var stream = new FileStream(
        filePath,
        FileMode.Append,
        FileAccess.Write,
        FileShare.None,
        bufferSize: 4096,
        options: FileOptions.Asynchronous);

    await stream.WriteAsync(source.AsMemory(0, count));
    await stream.FlushAsync();
}

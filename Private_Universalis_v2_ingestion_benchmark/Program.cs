
using MongoDB.Bson;
using Private_Universalis_v2_Ingestion.Models;
using Private_Universalis_v2_Ingestion.Spooling;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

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
Console.WriteLine($"Messages:              {MessageCount:N0}");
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

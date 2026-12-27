using Microsoft.Extensions.Options;
using Private_Universalis_v2_Contracts.Events;
using Private_Universalis_v2_Ingestion.Configuration;
using Private_Universalis_v2_Ingestion.Spooling;
using Private_Universalis_v2_Storage.Events;

namespace Private_Universalis_v2_Ingestion.Processing
{
    public sealed class SpoolProcessor : BackgroundService
    {
        private const int MaximumBatchRecords = 500;
        private const int MaximumBatchPayloadBytes = 4 * 1024 * 1024;

        private static readonly TimeSpan IdleDelay =
            TimeSpan.FromSeconds(2);

        private static readonly TimeSpan ErrorDelay =
            TimeSpan.FromSeconds(5);

        private readonly string _spoolDirectory;
        private readonly SpoolReader _reader;
        private readonly RawEventWriter _writer;
        private readonly ILogger<SpoolProcessor> _logger;

        public SpoolProcessor(
            IOptions<IngestionOptions> options,
            SpoolReader reader,
            RawEventWriter writer,
            ILogger<SpoolProcessor> logger)
        {
            _spoolDirectory = Path.GetFullPath(
                options.Value.SpoolDirectory);

            _reader = reader;
            _writer = writer;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            Directory.CreateDirectory(_spoolDirectory);

            string lockPath = Path.Combine(
                _spoolDirectory, ".processor.lock");

            FileStream processorLock;

            try
            {
                processorLock = new FileStream(
                    lockPath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None);
            }
            catch (IOException exception)
            {
                _logger.LogCritical(
                    exception,
                    "Another spool processor appears to be running.");

                throw;
            }

            await using (processorLock)
            {
                _logger.LogInformation(
                    "Spool processor started. Directory: {Directory}",
                    _spoolDirectory);

                while (!stoppingToken.IsCancellationRequested)
                {
                    try
                    {
                        string[] segments = Directory.GetFiles(
                            _spoolDirectory,
                            "*.segment",
                            SearchOption.TopDirectoryOnly);

                        Array.Sort(segments, StringComparer.Ordinal);

                        if (segments.Length == 0)
                        {
                            await Task.Delay(IdleDelay, stoppingToken);
                            continue;
                        }

                        await ProcessSegmentAsync(
                            segments[0], stoppingToken);
                    }
                    catch (OperationCanceledException)
                        when (stoppingToken.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception exception)
                    {
                        _logger.LogError(
                            exception,
                            "Spool processing failed. The segment will be retried.");

                        await Task.Delay(ErrorDelay, stoppingToken);
                    }
                }
            }

            _logger.LogInformation("Spool processor stopped.");
        }

        private async Task ProcessSegmentAsync(
            string segmentPath,
            CancellationToken cancellationToken)
        {
            string checkpointPath = segmentPath + ".checkpoint";

            long checkpointRecordCount =
                await SpoolCheckpoint.LoadAsync(
                    checkpointPath, cancellationToken);

            long recordsRead = 0;
            long recordsInserted = 0;

            var batch = new List<RawEvent>(
                MaximumBatchRecords);

            int batchPayloadBytes = 0;

            _logger.LogInformation(
                "Processing segment {Segment}. Resuming at record {RecordCount}.",
                Path.GetFileName(segmentPath),
                checkpointRecordCount);

            async Task FlushBatchAsync()
            {
                if (batch.Count == 0)
                    return;

                cancellationToken.ThrowIfCancellationRequested();

                long inserted = await _writer.InsertBatchAsync(batch);

                recordsInserted += inserted;

                // Advance the checkpoint only after ClickHouse
                // has acknowledged the insert.
                await SpoolCheckpoint.SaveAsync(
                    checkpointPath,
                    recordsRead,
                    cancellationToken);

                _logger.LogInformation(
                    "Segment {Segment}: batch acknowledged. " +
                    "Batch records: {BatchCount}, checkpoint: {Checkpoint}.",
                    Path.GetFileName(segmentPath),
                    batch.Count,
                    recordsRead);

                batch.Clear();
                batchPayloadBytes = 0;
            }

            await foreach (var spoolRecord in _reader.ReadFileAsync(
                segmentPath,
                cancellationToken: cancellationToken))
            {
                recordsRead++;

                // Skip records already covered by the checkpoint.
                if (recordsRead <= checkpointRecordCount)
                    continue;

                var rawEvent = new RawEvent
                {
                    EventId = spoolRecord.EventId,
                    ConnectionId = spoolRecord.ConnectionId,
                    SequenceNumber = spoolRecord.SequenceNumber,
                    ReceivedAtUtc = spoolRecord.ReceivedAtUtc,
                    PayloadSize = checked((uint)spoolRecord.Payload.Length),
                    Payload = spoolRecord.Payload
                };

                batch.Add(rawEvent);
                batchPayloadBytes += spoolRecord.Payload.Length;

                if (batch.Count >= MaximumBatchRecords ||
                    batchPayloadBytes >= MaximumBatchPayloadBytes)
                {
                    await FlushBatchAsync();
                }
            }

            await FlushBatchAsync();

            if (recordsRead < checkpointRecordCount)
            {
                throw new InvalidDataException(
                    "Checkpoint points beyond the end of the spool segment.");
            }

            cancellationToken.ThrowIfCancellationRequested();

            string processedDirectory = Path.Combine(
                _spoolDirectory, "Processed");

            Directory.CreateDirectory(processedDirectory);

            string destinationPath = Path.Combine(
                processedDirectory,
                Path.GetFileName(segmentPath));

            File.Move(segmentPath, destinationPath);

            if (File.Exists(checkpointPath))
                File.Delete(checkpointPath);

            _logger.LogInformation(
                "Completed segment {Segment}. " +
                "Records read: {RecordsRead}, records inserted: {RecordsInserted}.",
                Path.GetFileName(segmentPath),
                recordsRead,
                recordsInserted);
        }

        public Task ProcessOneSegmentAsync(
    string segmentPath,
    CancellationToken cancellationToken = default)
        {
            return ProcessSegmentAsync(segmentPath, cancellationToken);
        }
    }
}

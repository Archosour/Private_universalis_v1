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

        public Task ProcessOneSegmentAsync(
            string segmentPath,
            CancellationToken cancellationToken = default)
        {
            return ProcessSegmentAsync(segmentPath, cancellationToken);
        }

        private async Task ProcessSegmentAsync(
            string segmentPath,
            CancellationToken cancellationToken)
        {
            var fileInfo = new FileInfo(segmentPath);

            if (!fileInfo.Exists)
                throw new FileNotFoundException(
                    "Spool segment was not found.", segmentPath);

            string checkpointPath = segmentPath + ".checkpoint";

            SpoolCheckpoint? checkpoint =
                await SpoolCheckpoint.LoadAsync(
                    checkpointPath, cancellationToken);

            if (checkpoint != null)
            {
                if (!string.Equals(
                    checkpoint.SegmentFileName,
                    Path.GetFileName(segmentPath),
                    StringComparison.Ordinal))
                {
                    throw new InvalidDataException(
                        "Checkpoint belongs to a different segment.");
                }

                if (checkpoint.SegmentLength != fileInfo.Length)
                {
                    throw new InvalidDataException(
                        "Spool segment length changed after checkpoint creation.");
                }
            }

            long checkpointRecordCount =
                checkpoint?.RecordsProcessed ?? 0;

            Guid expectedLastEventId =
                checkpoint?.LastEventId ?? Guid.Empty;

            long recordsRead = 0;
            long recordsInserted = 0;

            Guid lastEventId = Guid.Empty;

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

                Guid batchLastEventId = batch[^1].EventId;

                var newCheckpoint = new SpoolCheckpoint
                {
                    SegmentFileName = Path.GetFileName(segmentPath),
                    SegmentLength = fileInfo.Length,
                    RecordsProcessed = recordsRead,
                    LastEventId = batchLastEventId
                };

                await SpoolCheckpoint.SaveAsync(
                    checkpointPath,
                    newCheckpoint,
                    cancellationToken);

                _logger.LogInformation(
                    "Segment {Segment}: batch acknowledged. " +
                    "Batch records: {BatchCount}, checkpoint: {Checkpoint}.",
                    Path.GetFileName(segmentPath),
                    batch.Count,
                    recordsRead);

                lastEventId = batchLastEventId;

                batch.Clear();
                batchPayloadBytes = 0;
            }

            await foreach (var spoolRecord in _reader.ReadFileAsync(
                segmentPath,
                cancellationToken: cancellationToken))
            {
                recordsRead++;

                if (recordsRead <= checkpointRecordCount)
                {
                    if (recordsRead == checkpointRecordCount)
                    {
                        if (spoolRecord.EventId != expectedLastEventId)
                        {
                            throw new InvalidDataException(
                                "Last event ID does not match the checkpoint.");
                        }

                        lastEventId = spoolRecord.EventId;
                    }

                    continue;
                }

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
    }

}

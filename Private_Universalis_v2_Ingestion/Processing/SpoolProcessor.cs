using Microsoft.Extensions.Options;
using Private_Universalis_v2_Contracts.Events;
using Private_Universalis_v2_Ingestion.Configuration;
using Private_Universalis_v2_Ingestion.Monitoring;
using Private_Universalis_v2_Ingestion.Spooling;
using Private_Universalis_v2_Storage.Events;
using Private_Universalis_v2_Storage.Transformation;
using System.Diagnostics;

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
        private readonly RawEventWriter _rawEventWriter;
        private readonly ListingEventWriter _listingEventWriter;
        private readonly SaleEventWriter _saleEventWriter;
        private readonly MarketEventTransformer _transformer;
        private readonly ILogger<SpoolProcessor> _logger;
        private readonly IngestionMetrics _metrics;

        private readonly TaskCompletionSource _executionCompleted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _drainRequested;
        private Exception? _executionFailure;

        public SpoolProcessor(
            IOptions<IngestionOptions> options,
            SpoolReader reader,
            RawEventWriter rawEventWriter,
            ListingEventWriter listingEventWriter,
            SaleEventWriter saleEventWriter,
            IngestionMetrics metrics,
            ILogger<SpoolProcessor> logger)
        {
            _spoolDirectory = Path.GetFullPath(
                options.Value.SpoolDirectory);

            _reader = reader;
            _rawEventWriter = rawEventWriter;
            _listingEventWriter = listingEventWriter;
            _saleEventWriter = saleEventWriter;
            _transformer = new MarketEventTransformer();
            _logger = logger;
            _metrics = metrics;
        }

        public async Task<bool> DrainAsync(
            TimeSpan timeout,
            CancellationToken cancellationToken = default)
        {
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(timeout),
                    "Timeout must be greater than zero.");
            }

            Interlocked.Exchange(ref _drainRequested, 1);

            try
            {
                await _executionCompleted.Task.WaitAsync(
                    timeout,
                    cancellationToken);

                if (_executionFailure != null)
                {
                    throw new InvalidOperationException(
                        "Spool processor stopped because of an execution failure.",
                        _executionFailure);
                }

                return true;
            }
            catch (TimeoutException)
            {
                _logger.LogWarning(
                    "Spool processor drain timed out after {Timeout}.",
                    timeout);

                return false;
            }
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            try
            {
                Directory.CreateDirectory(_spoolDirectory);

                string lockPath = Path.Combine(
                    _spoolDirectory,
                    ".processor.lock");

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

                            Array.Sort(
                                segments,
                                StringComparer.Ordinal);

                            if (segments.Length == 0)
                            {
                                if (Volatile.Read(ref _drainRequested) == 1)
                                {
                                    _logger.LogInformation(
                                        "Spool processor queue is empty. Drain completed.");

                                    break;
                                }

                                await Task.Delay(
                                    IdleDelay,
                                    stoppingToken);

                                continue;
                            }

                            _logger.LogDebug(
                                "Spool processor found {PendingSegments} pending segments.",
                                segments.Length);

                            await ProcessSegmentAsync(
                                segments[0],
                                stoppingToken);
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
                                "Spool processing failed. The segment will be retried after {RetryDelay} seconds.",
                                ErrorDelay.TotalSeconds);

                            try
                            {
                                await Task.Delay(
                                    ErrorDelay,
                                    stoppingToken);
                            }
                            catch (OperationCanceledException)
                                when (stoppingToken.IsCancellationRequested)
                            {
                                break;
                            }
                        }
                    }
                }

                _logger.LogInformation(
                    "Spool processor stopped.");
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                _logger.LogInformation(
                    "Spool processor cancelled.");
            }
            catch (Exception exception)
            {
                _executionFailure = exception;
                throw;
            }
            finally
            {
                _executionCompleted.TrySetResult();
            }
        }

        public Task ProcessOneSegmentAsync(
            string segmentPath,
            CancellationToken cancellationToken = default)
        {
            return ProcessSegmentAsync(
                segmentPath,
                cancellationToken);
        }

        private async Task ProcessSegmentAsync(
            string segmentPath,
            CancellationToken cancellationToken)
        {
            var segmentStopwatch = Stopwatch.StartNew();

            string segmentName = Path.GetFileName(segmentPath);

            string currentStage = "Initialisation";

            try
            {
                var fileInfo = new FileInfo(segmentPath);

                if (!fileInfo.Exists)
                {
                    throw new FileNotFoundException(
                        "Spool segment was not found.",
                        segmentPath);
                }

                string checkpointPath = segmentPath + ".checkpoint";

                currentStage = "Checkpoint loading";

                SpoolCheckpoint? checkpoint =
                    await SpoolCheckpoint.LoadAsync(
                        checkpointPath,
                        cancellationToken);

                if (checkpoint != null)
                {
                    if (!string.Equals(
                        checkpoint.SegmentFileName,
                        segmentName,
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

                long listingRecordsInserted = 0;
                long saleRecordsInserted = 0;

                var batch = new List<RawEvent>(
                    MaximumBatchRecords);

                int batchPayloadBytes = 0;

                _logger.LogInformation(
                    "Processing segment {Segment}. " +
                    "Size: {SegmentSizeMB:N2} MB. " +
                    "Resuming at record {RecordCount}.",
                    segmentName,
                    fileInfo.Length / 1024d / 1024d,
                    checkpointRecordCount);

                async Task FlushBatchAsync()
                {
                    if (batch.Count == 0)
                        return;

                    cancellationToken.ThrowIfCancellationRequested();

                    var batchStopwatch = Stopwatch.StartNew();

                    int batchRecordCount = batch.Count;
                    int payloadBytes = batchPayloadBytes;

                    try
                    {
                        // 1. Preserve original messages in raw_events.
                        currentStage = "Raw event insertion";

                        long inserted = await _rawEventWriter.InsertBatchAsync(batch);
                        _metrics.RecordClickHouseWrite();
                        recordsInserted += inserted;

                        // 2. Transform original BSON messages.
                        currentStage = "Market event transformation";

                        var listings =
                            new List<TransformedListingEvent>();

                        var sales =
                            new List<TransformedSaleEvent>();

                        foreach (var rawEvent in batch)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            var transformed =
                                _transformer.Transform(rawEvent);

                            listings.AddRange(transformed.Listings);
                            sales.AddRange(transformed.Sales);
                        }

                        // 3. Insert structured listing events.
                        currentStage = "Listing event insertion";

                        await _listingEventWriter.InsertBatchAsync(listings, cancellationToken);
                        _metrics.RecordClickHouseWrite();

                        // 4. Insert structured sale events.
                        currentStage = "Sale event insertion";

                        await _saleEventWriter.InsertBatchAsync(sales, cancellationToken);
                        _metrics.RecordClickHouseWrite();

                        // 5. Save checkpoint only after all inserts succeed.
                        currentStage = "Checkpoint saving";

                        Guid batchLastEventId = batch[^1].EventId;

                        var newCheckpoint = new SpoolCheckpoint
                        {
                            SegmentFileName = segmentName,
                            SegmentLength = fileInfo.Length,
                            RecordsProcessed = recordsRead,
                            LastEventId = batchLastEventId
                        };

                        await SpoolCheckpoint.SaveAsync(
                            checkpointPath,
                            newCheckpoint,
                            cancellationToken);

                        // 6. Update metrics only after successful checkpoint.
                        _metrics.RecordProcessed(
                            batch.Count,
                            listings.Count,
                            sales.Count);

                        listingRecordsInserted += listings.Count;
                        saleRecordsInserted += sales.Count;

                        batchStopwatch.Stop();

                        _logger.LogInformation(
                            "Segment {Segment}: batch completed. " +
                            "Raw messages: {RawCount}, listings: {ListingCount}, " +
                            "sales: {SaleCount}, payload: {PayloadMB:N2} MB, " +
                            "checkpoint: {Checkpoint}, duration: {Duration}.",
                            segmentName,
                            batchRecordCount,
                            listings.Count,
                            sales.Count,
                            payloadBytes / 1024d / 1024d,
                            recordsRead,
                            batchStopwatch.Elapsed);

                        batch.Clear();
                        batchPayloadBytes = 0;
                    }
                    catch (Exception exception)
                    {
                        batchStopwatch.Stop();

                        _logger.LogError(
                            exception,
                            "Segment {Segment}: batch failed during stage {Stage}. " +
                            "Batch records: {BatchRecords}, payload: {PayloadMB:N2} MB, " +
                            "duration: {Duration}.",
                            segmentName,
                            currentStage,
                            batchRecordCount,
                            payloadBytes / 1024d / 1024d,
                            batchStopwatch.Elapsed);

                        throw;
                    }
                }

                currentStage = "Spool segment reading";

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

                        currentStage = "Spool segment reading";
                    }
                }

                await FlushBatchAsync();

                if (recordsRead < checkpointRecordCount)
                {
                    throw new InvalidDataException(
                        "Checkpoint points beyond the end of the spool segment.");
                }

                cancellationToken.ThrowIfCancellationRequested();

                // 7. Archive the completed segment.
                currentStage = "Segment archival";

                string processedDirectory = Path.Combine(
                    _spoolDirectory,
                    "Processed");

                Directory.CreateDirectory(processedDirectory);

                string destinationPath = Path.Combine(
                    processedDirectory,
                    segmentName);

                File.Move(
                    segmentPath,
                    destinationPath);

                if (File.Exists(checkpointPath))
                    File.Delete(checkpointPath);

                segmentStopwatch.Stop();

                _logger.LogInformation(
                    "Completed segment {Segment}. " +
                    "Raw messages read: {RawCount}, raw records inserted: {RawInserted}, " +
                    "listing records: {ListingCount}, sale records: {SaleCount}, " +
                    "size: {SegmentSizeMB:N2} MB, duration: {Duration}.",
                    segmentName,
                    recordsRead,
                    recordsInserted,
                    listingRecordsInserted,
                    saleRecordsInserted,
                    fileInfo.Length / 1024d / 1024d,
                    segmentStopwatch.Elapsed);
            }
            catch (Exception exception)
            {
                segmentStopwatch.Stop();

                _logger.LogError(
                    exception,
                    "Segment {Segment} failed during stage {Stage}. " +
                    "Elapsed time: {Duration}. The segment will remain available for retry.",
                    segmentName,
                    currentStage,
                    segmentStopwatch.Elapsed);

                throw;
            }
        }
    }
}
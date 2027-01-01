
using Microsoft.Extensions.Options;
using Private_Universalis_v2_Contracts.Events;
using Private_Universalis_v2_Ingestion.Configuration;
using Private_Universalis_v2_Ingestion.Monitoring;
using Private_Universalis_v2_Ingestion.Spooling;
using Private_Universalis_v2_Storage.Events;
using Private_Universalis_v2_Storage.Transformation;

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

        private readonly TaskCompletionSource _executionCompleted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _drainRequested;
        private Exception? _executionFailure;
        private readonly IngestionMetrics _metrics;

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
                                "Spool processing failed. The segment will be retried.");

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

            long listingRecordsInserted = 0;
            long saleRecordsInserted = 0;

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

                // 1. Preserve the original messages in raw_events.
                long inserted = await _rawEventWriter.InsertBatchAsync(batch);

                recordsInserted += inserted;

                // 2. Transform the original BSON messages.
                var listings = new List<TransformedListingEvent>();
                var sales = new List<TransformedSaleEvent>();

                foreach (var rawEvent in batch)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var transformed = _transformer.Transform(rawEvent);

                    listings.AddRange(transformed.Listings);
                    sales.AddRange(transformed.Sales);
                }

                // 3. Insert structured listing events.
                await _listingEventWriter.InsertBatchAsync(
                    listings, cancellationToken);

                // 4. Insert structured sale events.
                await _saleEventWriter.InsertBatchAsync(
                    sales, cancellationToken);

                // 5. Only now is the batch fully processed.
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

                // 6. Update processing metrics only after successful checkpoint.
                _metrics.RecordProcessed(
                    batch.Count,
                    listings.Count,
                    sales.Count);

                listingRecordsInserted += listings.Count;
                saleRecordsInserted += sales.Count;

                _logger.LogInformation(
                    "Segment {Segment}: batch completed. " +
                    "Raw messages: {RawCount}, listings: {ListingCount}, " +
                    "sales: {SaleCount}, checkpoint: {Checkpoint}.",
                    Path.GetFileName(segmentPath),
                    batch.Count,
                    listings.Count,
                    sales.Count,
                    recordsRead);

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
                "Raw messages: {RawCount}, raw records inserted: {RawInserted}, " +
                "listing records: {ListingCount}, sale records: {SaleCount}.",
                Path.GetFileName(segmentPath),
                recordsRead,
                recordsInserted,
                listingRecordsInserted,
                saleRecordsInserted);
        }
    }
}

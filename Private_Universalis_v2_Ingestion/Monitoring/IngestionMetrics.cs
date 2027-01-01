namespace Private_Universalis_v2_Ingestion.Monitoring
{
    public sealed class IngestionMetrics
    {
        private readonly object _connectionLock = new();

        private long _messagesPersisted;
        private long _bytesPersisted;
        private long _lastMessageUtcTicks;
        private long _reconnectAttempts;

        private long _rawMessagesProcessed;
        private long _listingRecordsProcessed;
        private long _saleRecordsProcessed;
        private long _lastProcessedUtcTicks;

        private long _lastClickHouseWriteUtcTicks;

        private Guid? _connectionId;
        private bool _isConnected;

        public void SetConnection(Guid connectionId)
        {
            lock (_connectionLock)
            {
                _connectionId = connectionId;
                _isConnected = true;
            }
        }

        public void ClearConnection(Guid connectionId)
        {
            lock (_connectionLock)
            {
                if (_connectionId != connectionId)
                    return;

                _isConnected = false;
                _connectionId = null;
            }
        }

        public void RecordPersisted(int payloadLength)
        {
            Interlocked.Increment(ref _messagesPersisted);
            Interlocked.Add(ref _bytesPersisted, payloadLength);

            Interlocked.Exchange(
                ref _lastMessageUtcTicks,
                DateTime.UtcNow.Ticks);
        }

        public void RecordReconnectAttempt()
        {
            Interlocked.Increment(ref _reconnectAttempts);
        }

        public void RecordClickHouseWrite()
        {
            Interlocked.Exchange(
                ref _lastClickHouseWriteUtcTicks,
                DateTime.UtcNow.Ticks);
        }

        public void RecordProcessed(
            int rawMessageCount,
            int listingRecordCount,
            int saleRecordCount)
        {
            Interlocked.Add(
                ref _rawMessagesProcessed,
                rawMessageCount);

            Interlocked.Add(
                ref _listingRecordsProcessed,
                listingRecordCount);

            Interlocked.Add(
                ref _saleRecordsProcessed,
                saleRecordCount);

            Interlocked.Exchange(
                ref _lastProcessedUtcTicks,
                DateTime.UtcNow.Ticks);
        }

        public IngestionMetricsSnapshot GetSnapshot()
        {
            Guid? connectionId;
            bool isConnected;

            lock (_connectionLock)
            {
                connectionId = _connectionId;
                isConnected = _isConnected;
            }

            long messages = Interlocked.Read(ref _messagesPersisted);
            long bytes = Interlocked.Read(ref _bytesPersisted);
            long lastTicks = Interlocked.Read(ref _lastMessageUtcTicks);
            long reconnects = Interlocked.Read(ref _reconnectAttempts);

            long rawProcessed =
                Interlocked.Read(ref _rawMessagesProcessed);

            long listingsProcessed =
                Interlocked.Read(ref _listingRecordsProcessed);

            long salesProcessed =
                Interlocked.Read(ref _saleRecordsProcessed);

            long lastProcessedTicks =
                Interlocked.Read(ref _lastProcessedUtcTicks);

            long lastClickHouseWriteTicks =
                Interlocked.Read(ref _lastClickHouseWriteUtcTicks);

            DateTime? lastMessageUtc = lastTicks == 0
                ? null
                : new DateTime(lastTicks, DateTimeKind.Utc);

            DateTime? lastProcessedUtc = lastProcessedTicks == 0
                ? null
                : new DateTime(lastProcessedTicks, DateTimeKind.Utc);

            DateTime? lastClickHouseWriteUtc =
                lastClickHouseWriteTicks == 0
                    ? null
                    : new DateTime(
                        lastClickHouseWriteTicks,
                        DateTimeKind.Utc);

            return new IngestionMetricsSnapshot(
                connectionId,
                isConnected,
                messages,
                bytes,
                messages == 0 ? 0 : (double)bytes / messages,
                lastMessageUtc,
                reconnects,
                rawProcessed,
                listingsProcessed,
                salesProcessed,
                lastProcessedUtc,
                lastClickHouseWriteUtc);
        }
    }

    public sealed record IngestionMetricsSnapshot(
        Guid? ConnectionId,
        bool IsConnected,
        long MessagesPersisted,
        long BytesPersisted,
        double AverageMessageSize,
        DateTime? LastMessageUtc,
        long ReconnectAttempts,
        long RawMessagesProcessed,
        long ListingRecordsProcessed,
        long SaleRecordsProcessed,
        DateTime? LastProcessedUtc,
        DateTime? LastClickHouseWriteUtc);
}
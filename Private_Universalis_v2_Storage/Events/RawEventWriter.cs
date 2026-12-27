using ClickHouse.Driver;
using Private_Universalis_v2_Contracts.Events;
using System.Security.Cryptography;
using System.Text;

namespace Private_Universalis_v2_Storage.Events
{
    public sealed class RawEventWriter
    {
        private readonly ClickHouseClient _client;

        private const string TableName = "universalis.raw_events";

        private static readonly string[] Columns =
        [
            "event_id",
        "connection_id",
        "sequence_number",
        "received_at",
        "payload_size",
        "payload"
        ];

        private static readonly InsertOptions InsertSettings = new()
        {
            MaxDegreeOfParallelism = 1,

            ColumnTypes = new Dictionary<string, string>
            {
                ["event_id"] = "UUID",
                ["connection_id"] = "UUID",
                ["sequence_number"] = "UInt64",
                ["received_at"] = "DateTime64(7, 'UTC')",
                ["payload_size"] = "UInt32",
                ["payload"] = "String"
            }
        };

        public RawEventWriter(ClickHouseClient client)
        {
            _client = client;
        }

        public async Task<long> InsertBatchAsync(
            IReadOnlyCollection<RawEvent> events)
        {
            ArgumentNullException.ThrowIfNull(events);

            if (events.Count == 0)
                return 0;

            var rows = new List<object[]>(events.Count);

            foreach (var record in events)
            {
                if (record.EventId == Guid.Empty)
                    throw new ArgumentException("Event ID cannot be empty.");

                if (record.ConnectionId == Guid.Empty)
                    throw new ArgumentException("Connection ID cannot be empty.");

                if (record.ReceivedAtUtc.Kind != DateTimeKind.Utc)
                    throw new ArgumentException(
                        "ReceivedAtUtc must have DateTimeKind.Utc.");

                if (record.Payload.Length > 16 * 1024 * 1024)
                    throw new ArgumentException(
                        "Payload exceeds the maximum supported size.");

                if (record.PayloadSize != record.Payload.Length)
                    throw new ArgumentException(
                        "PayloadSize does not match the actual payload length.");

                rows.Add(
                [
                    record.EventId,
                record.ConnectionId,
                record.SequenceNumber,
                record.ReceivedAtUtc,
                record.PayloadSize,
                record.Payload
                ]);
            }

            string deduplicationToken = CreateBatchToken(events);

            var insertOptions = new InsertOptions
            {
                MaxDegreeOfParallelism = 1,

                ColumnTypes = InsertSettings.ColumnTypes,

                CustomSettings = new Dictionary<string, object>
                {
                    ["insert_deduplication_token"] = deduplicationToken
                }
            };

            return await _client.InsertBinaryAsync(
                TableName,
                Columns,
                rows,
                insertOptions);
        }

        private static string CreateBatchToken(
            IReadOnlyCollection<RawEvent> events)
        {
            using var hash = IncrementalHash.CreateHash(
                HashAlgorithmName.SHA256);

            hash.AppendData(Encoding.UTF8.GetBytes("universalis-spool-v1"));

            foreach (var record in events)
            {
                byte[] eventIdBytes = record.EventId.ToByteArray();
                hash.AppendData(eventIdBytes);
            }

            byte[] digest = hash.GetHashAndReset();

            return $"spool-v1-{Convert.ToHexString(digest)}";
        }
    }

}

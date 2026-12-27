using System.Text;
using ClickHouse.Driver;
using ClickHouse.Driver.ADO;
using Private_Universalis_v2_Storage.Transformation;
using System.Security.Cryptography;


namespace Private_Universalis_v2_Storage.Events
{




    public sealed class SaleEventWriter
    {
        private readonly ClickHouseClient _client;

        private const string TableName = "universalis.sale_events";

        private static readonly string[] Columns =
        [
            "event_id",
        "connection_id",
        "sequence_number",
        "record_index",
        "received_at",
        "event_timestamp",
        "item_id",
        "world_id",
        "hq",
        "price_per_unit",
        "quantity",
        "total",
        "on_mannequin",
        "buyer_name"
        ];

        public SaleEventWriter(ClickHouseClient client)
        {
            _client = client;
        }

        public async Task InsertBatchAsync(
            IReadOnlyCollection<TransformedSaleEvent> events,
            CancellationToken cancellationToken = default)
        {
            if (events.Count == 0)
                return;

            var rows = new List<object[]>(events.Count);

            foreach (var item in events)
            {
                Validate(item);

                rows.Add(
                [
                    item.EventId,
                item.ConnectionId,
                item.SequenceNumber,
                item.RecordIndex,
                item.ReceivedAtUtc,
                item.EventTimestamp,
                item.ItemId,
                item.WorldId,
                item.HQ,
                item.PricePerUnit,
                item.Quantity,
                item.Total,
                item.OnMannequin,
                item.BuyerName
                ]);
            }

            var insertOptions = new InsertOptions
            {
                MaxDegreeOfParallelism = 1,
                ColumnTypes = new Dictionary<string, string>
                {
                    ["event_id"] = "UUID",
                    ["connection_id"] = "UUID",
                    ["sequence_number"] = "UInt64",
                    ["record_index"] = "UInt32",
                    ["received_at"] = "DateTime64(7, 'UTC')",
                    ["event_timestamp"] = "DateTime64(3, 'UTC')",
                    ["item_id"] = "UInt32",
                    ["world_id"] = "UInt16",
                    ["hq"] = "Bool",
                    ["price_per_unit"] = "UInt64",
                    ["quantity"] = "UInt32",
                    ["total"] = "UInt64",
                    ["on_mannequin"] = "Bool",
                    ["buyer_name"] = "Nullable(String)"
                },
                CustomSettings = new Dictionary<string, object>
                {
                    ["insert_deduplication_token"] =
                        CreateBatchToken(events)
                }
            };

            await _client.InsertBinaryAsync(
                TableName,
                Columns,
                rows,
                insertOptions,
                cancellationToken);
        }

        private static void Validate(TransformedSaleEvent item)
        {
            if (item.EventId == Guid.Empty)
                throw new InvalidDataException("Sale EventId is empty.");

            if (item.ConnectionId == Guid.Empty)
                throw new InvalidDataException("Sale ConnectionId is empty.");

            if (item.ReceivedAtUtc.Kind != DateTimeKind.Utc)
                throw new InvalidDataException("ReceivedAtUtc must be UTC.");

            if (item.EventTimestamp.Kind != DateTimeKind.Utc)
                throw new InvalidDataException("EventTimestamp must be UTC.");
        }

        private static string CreateBatchToken(
            IReadOnlyCollection<TransformedSaleEvent> events)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            hash.AppendData(Encoding.UTF8.GetBytes("sale-events-v1"));

            foreach (var item in events)
            {
                hash.AppendData(item.EventId.ToByteArray());

                Span<byte> index = stackalloc byte[4];
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(
                    index, item.RecordIndex);

                hash.AppendData(index);
            }

            return "sale-v1-" +
                   Convert.ToHexString(hash.GetHashAndReset());
        }
    }

}

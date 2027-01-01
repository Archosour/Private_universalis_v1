using ClickHouse.Driver;
using Microsoft.Extensions.Logging;
using Private_Universalis_v2_Storage.Transformation;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Private_Universalis_v2_Storage.Events
{
    public sealed class ListingEventWriter
    {
        private readonly ClickHouseClient _client;
        private readonly ILogger<ListingEventWriter> _logger;

        private const string TableName = "universalis.listing_events";

        private static readonly string[] Columns =
        [
            "event_id",
            "connection_id",
            "sequence_number",
            "record_index",
            "received_at",
            "event_timestamp",
            "event_type",
            "item_id",
            "world_id",
            "listing_id",
            "price_per_unit",
            "quantity",
            "total",
            "tax",
            "hq",
            "is_crafted",
            "stain_id",
            "materia",
            "retainer_id",
            "retainer_name",
            "retainer_city",
            "seller_id",
            "on_mannequin"
        ];

        public ListingEventWriter(
            ClickHouseClient client,
            ILogger<ListingEventWriter> logger)
        {
            _client = client;
            _logger = logger;
        }

        public async Task InsertBatchAsync(
            IReadOnlyCollection<TransformedListingEvent> events,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(events);

            if (events.Count == 0)
                return;

            var stopwatch = Stopwatch.StartNew();

            try
            {
                var rows = new List<object[]>(events.Count);

                foreach (var item in events)
                {
                    Validate(item);

                    var materia = item.Materia
                        .Select(m => (object)new object[]
                        {
                            m.SlotId,
                            m.MateriaId
                        })
                        .ToArray();

                    rows.Add(
                    [
                        item.EventId,
                        item.ConnectionId,
                        item.SequenceNumber,
                        item.RecordIndex,
                        item.ReceivedAtUtc,
                        item.EventTimestamp,
                        item.EventType,
                        item.ItemId,
                        item.WorldId,
                        item.ListingId,
                        item.PricePerUnit,
                        item.Quantity,
                        item.Total,
                        item.Tax,
                        item.HQ,
                        item.IsCrafted,
                        item.StainId,
                        materia,
                        item.RetainerId,
                        item.RetainerName,
                        item.RetainerCity,
                        item.SellerId,
                        item.OnMannequin
                    ]);
                }

                string deduplicationToken = CreateBatchToken(events);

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
                        ["event_type"] = "String",
                        ["item_id"] = "UInt32",
                        ["world_id"] = "UInt16",
                        ["listing_id"] = "String",
                        ["price_per_unit"] = "UInt64",
                        ["quantity"] = "UInt32",
                        ["total"] = "UInt64",
                        ["tax"] = "UInt64",
                        ["hq"] = "Bool",
                        ["is_crafted"] = "Bool",
                        ["stain_id"] = "UInt16",
                        ["materia"] = "Array(Tuple(UInt16, UInt16))",
                        ["retainer_id"] = "Nullable(String)",
                        ["retainer_name"] = "Nullable(String)",
                        ["retainer_city"] = "UInt16",
                        ["seller_id"] = "Nullable(String)",
                        ["on_mannequin"] = "Bool"
                    },

                    CustomSettings = new Dictionary<string, object>
                    {
                        ["insert_deduplication_token"] = deduplicationToken
                    }
                };

                _logger.LogDebug(
                    "Inserting listing event batch into ClickHouse. " +
                    "Records: {RecordCount}, deduplication token: {DeduplicationToken}.",
                    events.Count,
                    deduplicationToken);

                await _client.InsertBinaryAsync(
                    TableName,
                    Columns,
                    rows,
                    insertOptions,
                    cancellationToken);

                stopwatch.Stop();

                _logger.LogInformation(
                    "Listing event batch inserted successfully. " +
                    "Records: {RecordCount}, duration: {Duration}.",
                    events.Count,
                    stopwatch.Elapsed);
            }
            catch (Exception exception)
            {
                stopwatch.Stop();

                _logger.LogError(
                    exception,
                    "Listing event batch insertion into ClickHouse failed. " +
                    "Records: {RecordCount}, duration: {Duration}.",
                    events.Count,
                    stopwatch.Elapsed);

                throw;
            }
        }

        private static void Validate(TransformedListingEvent item)
        {
            if (item.EventId == Guid.Empty)
                throw new InvalidDataException("Listing EventId is empty.");

            if (item.ConnectionId == Guid.Empty)
                throw new InvalidDataException("Listing ConnectionId is empty.");

            if (item.ReceivedAtUtc.Kind != DateTimeKind.Utc)
                throw new InvalidDataException("ReceivedAtUtc must be UTC.");

            if (item.EventTimestamp.Kind != DateTimeKind.Utc)
                throw new InvalidDataException("EventTimestamp must be UTC.");

            if (string.IsNullOrWhiteSpace(item.ListingId))
                throw new InvalidDataException("ListingId is empty.");

            if (item.EventType is not "listings/add" and not "listings/remove")
                throw new InvalidDataException("Invalid listing event type.");
        }

        private static string CreateBatchToken(
            IReadOnlyCollection<TransformedListingEvent> events)
        {
            using var hash = IncrementalHash.CreateHash(
                HashAlgorithmName.SHA256);

            hash.AppendData(
                Encoding.UTF8.GetBytes("listing-events-v1"));

            foreach (var item in events)
            {
                hash.AppendData(item.EventId.ToByteArray());

                Span<byte> index = stackalloc byte[4];

                BinaryPrimitives.WriteUInt32LittleEndian(
                    index,
                    item.RecordIndex);

                hash.AppendData(index);
            }

            return "listing-v1-" +
                   Convert.ToHexString(hash.GetHashAndReset());
        }
    }
}
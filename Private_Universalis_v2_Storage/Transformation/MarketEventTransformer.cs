using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using Private_Universalis_v2_Contracts.Events;
using Private_Universalis_v2_Contracts.Universalis;

namespace Private_Universalis_v2_Storage.Transformation
{
    public sealed class MarketEventTransformer
    {
        public TransformedMarketEvent Transform(RawEvent rawEvent)
        {
            ArgumentNullException.ThrowIfNull(rawEvent);

            if (rawEvent.Payload.Length == 0)
                return TransformedMarketEvent.Empty;

            var document = BsonSerializer.Deserialize<BsonDocument>(
                rawEvent.Payload);

            if (!document.TryGetValue("event", out var eventValue) ||
                eventValue.BsonType != BsonType.String)
            {
                return TransformedMarketEvent.Empty;
            }

            var eventType = eventValue.AsString;

            return eventType switch
            {
                "listings/add" or "listings/remove" =>
                    TransformListings(rawEvent, document, eventType),

                "sales/add" =>
                    TransformSales(rawEvent, document),

                _ => TransformedMarketEvent.Empty
            };
        }

        private static TransformedMarketEvent TransformListings(
            RawEvent rawEvent,
            BsonDocument document,
            string eventType)
        {
            var root = BsonSerializer.Deserialize<Root_Listings>(
                rawEvent.Payload);

            if (root.Item is null || root.World is null ||
                root.Listings is null)
            {
                return TransformedMarketEvent.Empty;
            }

            var records = new List<TransformedListingEvent>(
                root.Listings.Count);

            for (var index = 0; index < root.Listings.Count; index++)
            {
                var listing = root.Listings[index];

                var materia = listing.Materia?
                    .Select(ConvertMateria)
                    .ToArray() ?? [];

                records.Add(new TransformedListingEvent
                {
                    EventId = rawEvent.EventId,
                    ConnectionId = rawEvent.ConnectionId,
                    SequenceNumber = rawEvent.SequenceNumber,
                    RecordIndex = checked((uint)index),
                    ReceivedAtUtc = rawEvent.ReceivedAtUtc,
                    EventTimestamp = DateTimeOffset
                        .FromUnixTimeSeconds(listing.LastReviewTime)
                        .UtcDateTime,
                    EventType = eventType,
                    ItemId = checked((uint)root.Item.Value),
                    WorldId = checked((ushort)root.World.Value),
                    ListingId = listing.ListingID ?? string.Empty,
                    PricePerUnit = checked((ulong)listing.PricePerUnit),
                    Quantity = checked((uint)listing.Quantity),
                    Total = checked((ulong)listing.Total),
                    Tax = checked((ulong)listing.Tax),
                    HQ = listing.HQ,
                    IsCrafted = listing.IsCrafted,
                    StainId = checked((ushort)listing.StainID),
                    Materia = materia,
                    RetainerId = listing.RetainerID,
                    RetainerName = listing.RetainerName,
                    RetainerCity = checked((ushort)listing.RetainerCity),
                    SellerId = GetNullableString(listing.SellerID),
                    OnMannequin = listing.OnMannequin
                });
            }

            return new TransformedMarketEvent(records, []);
        }

        private static TransformedMarketEvent TransformSales(
            RawEvent rawEvent,
            BsonDocument document)
        {
            var root = BsonSerializer.Deserialize<Root_Sales>(
                rawEvent.Payload);

            if (root.Item is null || root.World is null ||
                root.Sales is null)
            {
                return TransformedMarketEvent.Empty;
            }

            var records = new List<TransformedSaleEvent>(
                root.Sales.Count);

            for (var index = 0; index < root.Sales.Count; index++)
            {
                var sale = root.Sales[index];

                records.Add(new TransformedSaleEvent
                {
                    EventId = rawEvent.EventId,
                    ConnectionId = rawEvent.ConnectionId,
                    SequenceNumber = rawEvent.SequenceNumber,
                    RecordIndex = checked((uint)index),
                    ReceivedAtUtc = rawEvent.ReceivedAtUtc,
                    EventTimestamp = DateTimeOffset
                        .FromUnixTimeSeconds(sale.Timestamp)
                        .UtcDateTime,
                    ItemId = checked((uint)root.Item.Value),
                    WorldId = checked((ushort)root.World.Value),
                    HQ = sale.HQ,
                    PricePerUnit = checked((ulong)sale.PricePerUnit),
                    Quantity = checked((uint)sale.Quantity),
                    Total = checked((ulong)sale.Total),
                    OnMannequin = sale.OnMannequin,
                    BuyerName = sale.BuyerName
                });
            }

            return new TransformedMarketEvent([], records);
        }

        private static MateriaEntry ConvertMateria(BsonValue value)
        {
            if (value.BsonType != BsonType.Document)
            {
                throw new InvalidDataException(
                    $"Expected materia BSON document, got {value.BsonType}.");
            }

            var document = value.AsBsonDocument;

            if (!document.TryGetValue("slotID", out var slotValue) ||
                !document.TryGetValue("materiaID", out var materiaValue))
            {
                throw new InvalidDataException(
                    "Materia document is missing slotID or materiaID.");
            }

            return new MateriaEntry(
                checked((ushort)slotValue.ToInt32()),
                checked((ushort)materiaValue.ToInt32()));
        }

        private static string? GetNullableString(BsonValue? value)
        {
            if (value is null || value.IsBsonNull)
                return null;

            return value.BsonType == BsonType.String
                ? value.AsString
                : value.ToString();
        }
    }

    public sealed record TransformedMarketEvent(
        List<TransformedListingEvent> Listings,
        List<TransformedSaleEvent> Sales)
    {
        public static TransformedMarketEvent Empty { get; } = new([], []);
    }

    public sealed class TransformedListingEvent
    {
        public Guid EventId { get; init; }
        public Guid ConnectionId { get; init; }
        public ulong SequenceNumber { get; init; }
        public uint RecordIndex { get; init; }
        public DateTime ReceivedAtUtc { get; init; }
        public DateTime EventTimestamp { get; init; }
        public string EventType { get; init; } = string.Empty;
        public uint ItemId { get; init; }
        public ushort WorldId { get; init; }
        public string ListingId { get; init; } = string.Empty;
        public ulong PricePerUnit { get; init; }
        public uint Quantity { get; init; }
        public ulong Total { get; init; }
        public ulong Tax { get; init; }
        public bool HQ { get; init; }
        public bool IsCrafted { get; init; }
        public ushort StainId { get; init; }
        public MateriaEntry[] Materia { get; init; } = [];
        public string? RetainerId { get; init; }
        public string? RetainerName { get; init; }
        public ushort RetainerCity { get; init; }
        public string? SellerId { get; init; }
        public bool OnMannequin { get; init; }
    }

    public sealed class TransformedSaleEvent
    {
        public Guid EventId { get; init; }
        public Guid ConnectionId { get; init; }
        public ulong SequenceNumber { get; init; }
        public uint RecordIndex { get; init; }
        public DateTime ReceivedAtUtc { get; init; }
        public DateTime EventTimestamp { get; init; }
        public uint ItemId { get; init; }
        public ushort WorldId { get; init; }
        public bool HQ { get; init; }
        public ulong PricePerUnit { get; init; }
        public uint Quantity { get; init; }
        public ulong Total { get; init; }
        public bool OnMannequin { get; init; }
        public string? BuyerName { get; init; }
    }

    public sealed record MateriaEntry(
    ushort SlotId,
    ushort MateriaId);

}

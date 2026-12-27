using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Private_Universalis_v2_Contracts.Universalis
{
    [BsonIgnoreExtraElements]
    public sealed class Listing
    {
        [BsonElement("lastReviewTime")]
        public long LastReviewTime { get; set; }

        [BsonElement("pricePerUnit")]
        public int PricePerUnit { get; set; }

        [BsonElement("quantity")]
        public int Quantity { get; set; }

        [BsonElement("stainID")]
        public int StainID { get; set; }

        [BsonElement("worldName")]
        public BsonValue? WorldName { get; set; }

        [BsonElement("worldID")]
        public BsonValue? WorldID { get; set; }

        [BsonElement("creatorName")]
        public BsonValue? CreatorName { get; set; }

        [BsonElement("creatorID")]
        public BsonValue? CreatorID { get; set; }

        [BsonElement("hq")]
        public bool HQ { get; set; }

        [BsonElement("isCrafted")]
        public bool IsCrafted { get; set; }

        [BsonElement("listingID")]
        public string? ListingID { get; set; }

        [BsonElement("materia")]
        public BsonArray? Materia { get; set; }

        [BsonElement("onMannequin")]
        public bool OnMannequin { get; set; }

        [BsonElement("retainerCity")]
        public int RetainerCity { get; set; }

        [BsonElement("retainerID")]
        public string? RetainerID { get; set; }

        [BsonElement("retainerName")]
        public string? RetainerName { get; set; }

        [BsonElement("sellerID")]
        public BsonValue? SellerID { get; set; }

        [BsonElement("total")]
        public int Total { get; set; }

        [BsonElement("tax")]
        public int Tax { get; set; }
    }
}

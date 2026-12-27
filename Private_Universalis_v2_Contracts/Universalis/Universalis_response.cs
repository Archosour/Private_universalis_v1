using MongoDB.Bson.Serialization.Attributes;

namespace Private_Universalis_v2_Contracts.Universalis
{
    [BsonIgnoreExtraElements]
    public class Universalis_Response
    {
        [BsonElement("event")]
        public string? Event { get; set; }

        [BsonElement("item")]
        public int? Item { get; set; }

        [BsonElement("world")]
        public int? World { get; set; }
    }

    [BsonIgnoreExtraElements]
    public sealed class Root_Listings : Universalis_Response
    {
        [BsonElement("listings")]
        public List<Listing>? Listings { get; set; }
    }

    [BsonIgnoreExtraElements]
    public sealed class Root_Sales : Universalis_Response
    {
        [BsonElement("sales")]
        public List<Recent_Sale>? Sales { get; set; }
    }
}

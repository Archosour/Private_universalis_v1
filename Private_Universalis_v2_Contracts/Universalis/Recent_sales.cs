using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Private_Universalis_v2_Contracts.Universalis;

[BsonIgnoreExtraElements]
public sealed class Recent_Sale
{
    [BsonElement("hq")]
    public bool HQ { get; set; }

    [BsonElement("pricePerUnit")]
    public int PricePerUnit { get; set; }

    [BsonElement("quantity")]
    public int Quantity { get; set; }

    [BsonElement("timestamp")]
    public long Timestamp { get; set; }

    [BsonElement("onMannequin")]
    public bool OnMannequin { get; set; }

    [BsonElement("worldName")]
    public BsonValue? WorldName { get; set; }

    [BsonElement("worldID")]
    public BsonValue? WorldID { get; set; }

    [BsonElement("buyerName")]
    public string? BuyerName { get; set; }

    [BsonElement("total")]
    public int Total { get; set; }
}
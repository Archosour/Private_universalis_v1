namespace Private_Universalis_v2_Contracts.Universalis
{
    public class Listing
    {
        public int? lastReviewTime { get; set; }
        public int? pricePerUnit { get; set; }
        public int? quantity { get; set; }
        public int? stainID { get; set; }
        public string? worldName { get; set; }
        public int? worldID { get; set; }
        public string? creatorName { get; set; }
        public object? creatorID { get; set; }
        public bool? hq { get; set; }
        public bool? isCrafted { get; set; }
        public string? listingID { get; set; }
        public List<object?>? materia { get; set; }
        public bool? onMannequin { get; set; }
        public int? retainerCity { get; set; }
        public string? retainerID { get; set; }
        public string? retainerName { get; set; }
        public object? sellerID { get; set; }
        public int? total { get; set; }
        public int? tax { get; set; }
        public int? itemID { get; set; }
    }
}

namespace Private_Universalis_v2_Contracts.Universalis
{
    public class Recent_Sale
    {
        public int? item_id { get; set; }
        public bool? hq { get; set; }
        public int? pricePerUnit { get; set; }
        public int? quantity { get; set; }
        public int? timestamp { get; set; }
        public bool? onMannequin { get; set; }
        public string? buyerName { get; set; }
        public int? total { get; set; }
        public string? worldName { get; set; }
        public int? worldID { get; set; }
    }
}

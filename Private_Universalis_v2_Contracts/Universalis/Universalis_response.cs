namespace Private_Universalis_v2_Contracts.Universalis
{
    public class Universalis_Response
    {
        public string? @event { get; set; }
        public int? item { get; set; }
        public int? world { get; set; }
    }

    public class Root_Listings : Universalis_Response
    {
        public List<Listing>? listings { get; set; }
    }

    public class Root_Sales : Universalis_Response
    {
        public List<Recent_Sale>? sales { get; set; }
    }
}

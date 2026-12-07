using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Private_universalis_v1
{
    // Root myDeserializedClass = JsonConvert.DeserializeObject<Root>(myJsonResponse);
    public class Listing
    {
        public int lastReviewTime { get; set; }
        public int pricePerUnit { get; set; }
        public int quantity { get; set; }
        public int stainID { get; set; }
        public object worldName { get; set; }
        public object worldID { get; set; }
        public string creatorName { get; set; }
        public object creatorID { get; set; }
        public bool hq { get; set; }
        public bool isCrafted { get; set; }
        public string listingID { get; set; }
        public List<object> materia { get; set; }
        public bool onMannequin { get; set; }
        public int retainerCity { get; set; }
        public string retainerID { get; set; }
        public string retainerName { get; set; }
        public object sellerID { get; set; }
        public int total { get; set; }
        public int tax { get; set; }
        public int itemID { get; set; }
    }

    public class Root_Listings
    {
        public string @event { get; set; }
        public int item { get; set; }
        public int world { get; set; }
        public List<Listing> listings { get; set; }
    }

    public class Item
    {
        public int item_id { get; set; }
        public List<Listing> listings { get; set; }
        public Translation Names { get; set; }
        public string name { get => Names.En; }
    }

}

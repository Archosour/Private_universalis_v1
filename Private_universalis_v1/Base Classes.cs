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
        [DataGridColumn(Header = "Item id", Width = 50, Visible = true)]
        public int item_id { get; set; }

        [DataGridColumn(Header = "Listings", Width = 100, Visible = false)]
        public List<Listing> listings { get; set; }

        [DataGridColumn(Header = "Names", Width = 100, Visible = false)]
        public Translation Names { get; set; }

        [DataGridColumn(Header = "Name", Width = 300, Visible = true)]
        public string name { get => Names.En; }
    }

    public class Item_on_sale : Item
    {
        [DataGridColumn(Header = "Amount", Width = 50, Visible = true)]
        public int Amount { get => Get_amount(); }

        [DataGridColumn(Header = "Lowest", Width = 50, Visible = true)]
        public int Lowest { get => Get_lowest(); }

        [DataGridColumn(Header = "Total", Width = 50, Visible = false)]
        public int Total { get => Get_total(); }

        [DataGridColumn(Header = "Avarage", Width = 50, Visible = true)]
        public decimal Average { get => Get_average(); }

        private int Get_amount()
        {
            int _amount = 0;

            foreach (var item in listings)
            {
                _amount += item.quantity;
            }

            return _amount;
        }

        private int Get_lowest()
        {
            int _lowest = int.MaxValue;

            foreach (var item in listings)
            {
                if (item.pricePerUnit < _lowest)
                    _lowest = item.pricePerUnit;
            }

            return _lowest;
        }

        private int Get_total()
        {
            int _total = 0;

            foreach (var item in listings)
            {
                _total += item.total;
            }

            return _total;

        }

        private decimal Get_average()
        {
            return Total / Amount;
        }
    }

}

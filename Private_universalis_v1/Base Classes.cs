using System.Collections.Generic;

#nullable enable

namespace Private_universalis_v1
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

    public class Listing
    {
        public int? lastReviewTime { get; set; }

        [DataGridColumn(Header = "Price", Width = 50, Visible = true)]
        public int? pricePerUnit { get; set; }

        [DataGridColumn(Header = "Amount", Width = 50, Visible = true)]
        public int? quantity { get; set; }
        public int? stainID { get; set; }

        [DataGridColumn(Header = "World", Width = 75, Visible = true)]
        public string? worldName { get; set; }

        [DataGridColumn(Header = "World id", Width = 50, Visible = true)]
        public int? worldID { get; set; }
        public string? creatorName { get; set; }
        public object? creatorID { get; set; }

        [DataGridColumn(Header = "HQ", Width = 30, Visible = true)]
        public bool? hq { get; set; }
        public bool? isCrafted { get; set; }
        public string? listingID { get; set; }
        public List<object?>? materia { get; set; }
        public bool? onMannequin { get; set; }
        public int? retainerCity { get; set; }
        public string? retainerID { get; set; }

        [DataGridColumn(Header = "Retainer", Width = 150, Visible = true)]
        public string? retainerName { get; set; }
        public object? sellerID { get; set; }

        [DataGridColumn(Header = "Total", Width = 50, Visible = true)]
        public int? total { get; set; }
        public int? tax { get; set; }

        [DataGridColumn(Header = "Item id", Width = 50, Visible = true)]
        public int? itemID { get; set; }
    }

    public class Item
    {
        [DataGridColumn(Header = "Item id", Width = 50, Visible = true)]
        public int? item_id { get; set; }
        public List<Listing>? listings { get; set; }
        public List<Recent_Sale>? sales { get; set; }
        public Translation Names { get; set; } = new();

        [DataGridColumn(Header = "Name", Width = 300, Visible = true)]
        public string? name { get => Names.En; }
    }

    public class Item_on_sale : Item
    {
        public Item_on_sale(Item Input)
        {
            item_id = Input.item_id;
            listings = Input.listings;
            sales = Input.sales;
            Names = Input.Names;
        }

        public Item_on_sale()
        {
        }

        [DataGridColumn(Header = "Amount", Width = 50, Visible = true)]
        public int? Amount { get => Get_amount(); }

        [DataGridColumn(Header = "Lowest", Width = 50, Visible = true)]
        public int? Lowest { get => Get_lowest(); }

        [DataGridColumn(Header = "Total", Width = 50)]
        public int? Total { get => Get_total(); }

        [DataGridColumn(Header = "Avarage", Width = 50, Visible = true)]
        public decimal? Average { get => Get_average(); }

        private int? Get_amount()
        {
            int _amount = 0;

            if (listings != null)
            {
                foreach (var item in listings)
                {
                    if (item.quantity == null) continue;

                    _amount += (int)item.quantity;
                }
            }
            return _amount;
        }

        private int? Get_lowest()
        {
            int _lowest = int.MaxValue;

            if (listings != null)
            {
                foreach (var item in listings)
                {
                    if (item.pricePerUnit == null) continue;

                    if (item.pricePerUnit < _lowest) _lowest = (int)item.pricePerUnit;
                }
            }

            if (_lowest == int.MaxValue) return null;

            return _lowest;
        }

        private int? Get_total()
        {
            int _total = 0;

            if (listings != null)
            {
                foreach (var item in listings)
                {
                    if (item.total == null) continue;
                    _total += (int)item.total;
                }
            }

            return _total;

        }

        private decimal? Get_average()
        {
            if (listings != null)
            {
                return Total / Amount;
            }
            
            return 0;
        }
    }

    public class Recent_Sale
    {
        [DataGridColumn(Header = "Item id", Width = 50, Visible = true)]
        public int? item_id { get; set; }

        [DataGridColumn(Header = "HQ", Width = 30, Visible = true)]
        public bool? hq { get; set; }

        [DataGridColumn(Header = "Each", Width = 50, Visible = true)]
        public int? pricePerUnit { get; set; }

        [DataGridColumn(Header = "Quantity", Width = 50, Visible = true)]
        public int? quantity { get; set; }

        [DataGridColumn(Header = "Timestamp", Width = 100, Visible = true)]
        public int? timestamp { get; set; }
        public bool? onMannequin { get; set; }

        [DataGridColumn(Header = "Buyer", Width = 100, Visible = true)]
        public string? buyerName { get; set; }

        [DataGridColumn(Header = "Total", Width = 60, Visible = true)]
        public int? total { get; set; }

        [DataGridColumn(Header = "World", Width = 60, Visible = true)]
        public string? worldName { get; set; }

        [DataGridColumn(Header = "World", Width = 60, Visible = true)]
        public int? worldID { get; set; }
    }

    public class Get_Listing_root
    {
        public int? itemID { get; set; }
        public int? worldID { get; set; }
        public long lastUploadTime { get; set; }
        public List<Listing>? listings { get; set; }
        public List<Recent_Sale>? recentHistory { get; set; }
        public decimal? currentAveragePrice { get; set; }
        public decimal? currentAveragePriceNQ { get; set; }
        public decimal? currentAveragePriceHQ { get; set; }
        public double? regularSaleVelocity { get; set; }
        public double? nqSaleVelocity { get; set; }
        public double? hqSaleVelocity { get; set; }
        public decimal? averagePrice { get; set; }
        public decimal? averagePriceNQ { get; set; }
        public decimal? averagePriceHQ { get; set; }
        public int? minPrice { get; set; }
        public int? minPriceNQ { get; set; }
        public int? minPriceHQ { get; set; }
        public int? maxPrice { get; set; }
        public int? maxPriceNQ { get; set; }
        public int? maxPriceHQ { get; set; }
        public string? worldName { get; set; }
        public int? listingsCount { get; set; }
        public int? recentHistoryCount { get; set; }
        public int? unitsForSale { get; set; }
        public int? unitsSold { get; set; }
        public bool hasData { get; set; }
    }
}

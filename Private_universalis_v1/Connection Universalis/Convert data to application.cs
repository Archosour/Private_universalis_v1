using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Private_universalis_v1
{
    public partial class Main_Window
    {
        /// <summary>
        /// Listing sorted by orign world
        /// </summary>
        Dictionary<int, List<Listing>> Stored_listings_per_world = new();

        /// <summary>
        /// Sales sorted by orign world
        /// </summary>
        Dictionary<int, List<Recent_Sale>> Stored_sales_per_world = new();

        /// <summary>
        /// Items stored by itemId
        /// </summary>
        Dictionary<int, Item> Stored_items_by_id = new();

        private readonly Dictionary<int, HashSet<string>>ItemListingIds = new();

        private void Handle_items(Root_Listings incomingListings)
        {
            try
            {
                int itemId = (int)incomingListings.item;

                if (!Stored_items_by_id.TryGetValue(itemId, out var currentItem))
                {
                    currentItem = new Item
                    {
                        item_id = itemId,
                        listings = new List<Listing>()
                    };

                    Stored_items_by_id[itemId] = currentItem;
                    ItemListingIds[itemId] = new HashSet<string>();

                    pendingItems.Enqueue(new Item_on_sale(currentItem));
                }

                var listingIds = ItemListingIds[itemId];

                foreach (var listing in incomingListings.listings)
                {
                    listing.itemID = itemId;
                    listing.worldID = incomingListings.world;

                    if (listingIds.Add(listing.listingID))
                    {
                        currentItem.listings.Add(listing);
                    }
                }
            }
            catch (Exception ex)
            {
                LogMessage("Error handling items: " + ex.Message);
            }
        }

        private readonly Dictionary<int, HashSet<int>> SalesIdsPerWorld = new();

        private void Handle_sales(Root_Sales incomingSales)
        {
            try
            {
                foreach (var sale in incomingSales.sales)
                {
                    sale.item_id = incomingSales.item;
                    sale.worldID = incomingSales.world;

                    if (!Stored_sales_per_world.TryGetValue(
                            (int)sale.worldID, out var storedSales))
                    {
                        storedSales = new List<Recent_Sale>();
                        Stored_sales_per_world[(int)sale.worldID] = storedSales;
                        SalesIdsPerWorld[(int)sale.worldID] = new HashSet<int>();
                    }

                    var saleIds = SalesIdsPerWorld[(int)sale.worldID];

                    if (saleIds.Add((int)sale.timestamp))
                    {
                        storedSales.Add(sale);
                        pendingSales.Enqueue(sale);
                    }
                }
            }
            catch (Exception ex)
            {
                LogMessage("Error handling sales: " + ex.Message);
            }
        }

        private Dictionary<int, HashSet<string>> ListingIdsByWorld = new();

        private void Handle_lisings(Root_Listings listings)
        {
            int? world = listings.world;

            if (world == null) return;

            int worldId = world.Value;

            if (!Stored_listings_per_world.TryGetValue(worldId, out var currentList))
            {
                currentList = new List<Listing>();
                Stored_listings_per_world.Add(worldId, currentList);
                ListingIdsByWorld.Add(worldId, new HashSet<string>());
            }

            var ids = ListingIdsByWorld[worldId];

            foreach (var item in listings.listings)
            {
                item.itemID = listings.item;
                item.worldID = listings.world;

                string id = item.listingID.ToString();

                if (ids.Add(id))
                {
                    currentList.Add(item);
                    pendingListings.Enqueue(item);
                }
            }
        }

    }
}

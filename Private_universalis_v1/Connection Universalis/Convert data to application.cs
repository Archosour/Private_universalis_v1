using System.Collections.Generic;
using System.Linq;

namespace Private_universalis_v1
{
    public partial class Main_Window
    {
        /// <summary>
        /// Listing sorted by orign world
        /// </summary>
        Dictionary<int, List<Listing>> Stored_listings_per_world = new();

        /// <summary>
        /// Items stored by itemId
        /// </summary>
        Dictionary<int, Item> Stored_items_by_id = new();

        private void Handle_items(Root_Listings Incomming_listings)
        {
            try
            {
                foreach (var item in Incomming_listings.listings)
                {
                    item.itemID = Incomming_listings.item;
                }

                int Item_id = Incomming_listings.world;

                if (Stored_items_by_id.TryGetValue(Item_id, out Item Current_item) == false)
                    Stored_items_by_id.Add(Item_id, new() { item_id = Item_id, listings = Incomming_listings.listings, Names = Translations.Data[Item_id] } );
                else
                {
                    List<Listing> Incomming = Incomming_listings.listings;

                    List<Listing> New_list = Current_item.listings.Concat(Incomming)
                        .GroupBy(x => x.listingID)
                        .Select(g => g.First())
                        .ToList();

                    Stored_items_by_id[Item_id].listings = New_list;
                }
            }
            catch { }
            //finally
            //{
            //    foreach (var Per_world in Stored_items_by_id)
            //    {
            //        foreach (var item in Per_world.Value)
            //        {
            //            if (!displayedItems.Any(x => x.item_id == item.itemID))
            //            {
            //                displayedItems.Add(new() { item_id = item.itemID, listings = new() { item }, Names = Translations.Data[item.itemID] });
            //            }
            //        }
            //    }
            //}
        }

        private void Handle_lisings(Root_Listings listings)
        {
            try
            {
                int World = listings.world;

                if (Stored_listings_per_world.TryGetValue(World, out List<Listing> Current_list) == false)
                    Stored_listings_per_world.Add(World, listings.listings);
                else
                {
                    List<Listing> Incomming = listings.listings;

                    List<Listing> New_list = Current_list.Concat(Incomming)
                        .GroupBy(x => x.listingID)
                        .Select(g => g.First())
                        .ToList();

                    Stored_listings_per_world[World] = New_list;
                }
            }
            catch { }
            //finally
            //{
            //    foreach (var Per_world in Stored_listings_per_world)
            //    {
            //        foreach (var item in Per_world.Value)
            //        {
            //            if (!displayedListings.Any(x => x.listingID == item.listingID))
            //            {
            //                displayedListings.Add(item);
            //            }
            //        }
            //    }
            //}
        }

    }
}

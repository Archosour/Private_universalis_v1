using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;

namespace Private_universalis_v1
{
    public partial class Main_Window : Form
    {
        private async void Items_Grid_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
                return;

            //Enable_live_update = false;
            uiUpdateTimer.Enabled = false;

            var row = Items_Grid.Rows[e.RowIndex];

            int Item_id = (int)row.Cells[nameof(Item_on_sale.item_id)].Value;

            // Asynchronous GET request

            try
            {
                var Response = await Get_listings("lich", Item_id);

                try
                {

                    List<Listing> Listings_request = Response.Listings;
                    displayedListings.Clear();
                    Display_listings_hashset.Clear();

                    foreach (var item in Listings_request)
                    {
                        if (Display_listings_hashset.Add(item.listingID))
                        {
                            displayedListings.Add(item);
                        }

                        //if (!displayedListings.Any(x => x.listingID == item.listingID))
                        //{
                        //    displayedListings.Add(item);
                        //}
                    }

                    List<Listing> Listings = Stored_items_by_id[Item_id].listings;
                    
                    foreach (var item in Listings)
                    {
                        if (Display_listings_hashset.Add(item.listingID))
                        {
                            displayedListings.Add(item);
                        }

                        //if (!displayedListings.Any(x => x.listingID == item.listingID))
                        //{
                        //    displayedListings.Add(item);
                        //}
                    }

                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                }

                try
                {
                    
                    List<Recent_Sale> Recent_sales_request = Response.Historical_sales;
                    displayedHistory.Clear();
                    Display_history_hashset.Clear();

                    foreach (var item in Recent_sales_request)
                    {
                        if (Display_history_hashset.Add($"{item.item_id}{item.timestamp}{item.worldID}"))
                        {
                            displayedHistory.Add(item);
                        }
                        //if (!displayedHistory.Any(x => x.timestamp == item.timestamp))
                        //{
                        //    displayedHistory.Add(item);
                        //}
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
            
        }

        private async void btnConnect_Click(object sender, EventArgs e)
        {
            btnConnect.Enabled = false;
            uiUpdateTimer.Enabled = true;

            try
            {
                await ConnectWebSocket();
            }
            finally
            {
                btnConnect.Enabled = true;
            }
        }

        private async void btnDisconnect_Click(object sender, EventArgs e)
        {
            if (ws == null)
                return;

            try
            {
                // Stop the receive loop
                cts?.Cancel();

                // Don't call CloseOutputAsync here.
                // The connection may already have been closed by the server.

                LogMessage("Disconnecting...");
            }
            catch (Exception ex)
            {
                LogMessage("Disconnect error: " + ex.Message);
            }
        }

        private void Enable_live_update_button_Click(object sender, EventArgs e)
        {
            //Enable_live_update = true;

            uiUpdateTimer.Enabled = true;
        }
    }
}

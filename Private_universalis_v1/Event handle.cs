using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;

namespace Private_universalis_v1
{
    public partial class Main_Window : Form
    {
        private async void Items_Grid_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
                return;

            Show_default_screen = false;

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

                    foreach (var item in Listings_request)
                    {
                        if (!displayedListings.Any(x => x.listingID == item.listingID))
                        {
                            displayedListings.Add(item);
                        }
                    }

                    List<Listing> Listings = Stored_items_by_id[Item_id].listings;
                    
                    foreach (var item in Listings)
                    {
                        if (!displayedListings.Any(x => x.listingID == item.listingID))
                        {
                            displayedListings.Add(item);
                        }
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

                    foreach (var item in Recent_sales_request)
                    {
                        if (!displayedHistory.Any(x => x.timestamp == item.timestamp))
                        {
                            displayedHistory.Add(item);
                        }
                    }

                    //List<Recent_Sale> Sales = Stored_sales_per_world[36];
                    //
                    //foreach (var item in Sales)
                    //{
                    //    if (!displayedHistory.Any(x => x.item_id == item.item_id))
                    //    {
                    //        displayedHistory.Add(item);
                    //    }
                    //}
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

        private void Default_Window_button_Click(object sender, EventArgs e)
        {
            try
            {
                foreach (var listing in Stored_items_by_id)
                {
                    foreach (var item in listing.Value.listings)
                    {
                        if (!displayedListings.Any(x => x.listingID == item.listingID))
                        {
                            displayedListings.Add(item);
                        }
                    }
                }

                List<Recent_Sale> Sales = Stored_sales_per_world[36];
                displayedHistory.Clear();

                foreach (var item in Sales)
                {
                    if (!displayedHistory.Any(x => x.item_id == item.item_id))
                    {
                        displayedHistory.Add(item);
                    }
                }
            }
            catch { }
            finally
            {
                Show_default_screen = true;
            }
        }
    }
}

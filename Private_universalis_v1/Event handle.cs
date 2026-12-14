using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using static System.Windows.Forms.VisualStyles.VisualStyleElement;

namespace Private_universalis_v1
{
    public partial class Main_Window : Form
    {
        private async void Items_Grid_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;

            uiUpdateTimer.Enabled = false;

            var row = Items_Grid.Rows[e.RowIndex];

            int Item_id = (int)row.Cells[nameof(Item_on_sale.item_id)].Value;

            Setup_listings_from_request(Item_id);

            //try
            //{
            //    var Response = await Get_listings("lich", Item_id);
            //
            //    try
            //    {
            //        List<Listing> Listings_request = Response.Listings;
            //        displayedListings.Clear();
            //        Display_listings_hashset.Clear();
            //
            //        foreach (var item in Listings_request)
            //        {
            //            if (Display_listings_hashset.Add(item.listingID))
            //            {
            //                displayedListings.Add(item);
            //            }
            //        }
            //
            //        List<Listing> Listings = Stored_items_by_id[Item_id].listings;
            //        
            //        foreach (var item in Listings)
            //        {
            //            if (Display_listings_hashset.Add(item.listingID))
            //            {
            //                displayedListings.Add(item);
            //            }
            //        }
            //
            //    }
            //    catch (Exception ex)
            //    {
            //        Debug.WriteLine(ex);
            //    }
            //
            //    try
            //    {
            //        List<Recent_Sale> Recent_sales_request = Response.Historical_sales;
            //        displayedHistory.Clear();
            //        Display_history_hashset.Clear();
            //
            //        foreach (var item in Recent_sales_request)
            //        {
            //            if (Display_history_hashset.Add($"{item.item_id}{item.timestamp}{item.worldID}"))
            //            {
            //                displayedHistory.Add(item);
            //            }
            //        }
            //    }
            //    catch (Exception ex)
            //    {
            //        Debug.WriteLine(ex);
            //    }
            //}
            //catch (Exception ex)
            //{
            //    Debug.WriteLine(ex);
            //}
            
        }

        private async void Setup_listings_from_request(int Item_id)
        {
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
                    }

                    List<Listing> Listings = Stored_items_by_id[Item_id].listings;

                    foreach (var item in Listings)
                    {
                        if (Display_listings_hashset.Add(item.listingID))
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
                    Display_history_hashset.Clear();

                    foreach (var item in Recent_sales_request)
                    {
                        if (Display_history_hashset.Add($"{item.item_id}{item.timestamp}{item.worldID}"))
                        {
                            displayedHistory.Add(item);
                        }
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

        private async void Button_connect_click(object sender, EventArgs e)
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

        private void Button_disconnect_click(object sender, EventArgs e)
        {
            if (ws == null) return;

            try
            {
                cts?.Cancel();

                LogMessage("Disconnecting...");
            }
            catch (Exception ex)
            {
                LogMessage("Disconnect error: " + ex.Message);
            }
        }

        private void Enable_live_update_button_Click(object sender, EventArgs e)
        {
            RestoreAllLiveData();

            uiUpdateTimer.Enabled = true;
        }

        private void Item_Name_input_box_TextUpdate(object sender, EventArgs e)
        {
            if (_updating) return;

            _updating = true;

            string search = Item_Name_dropdown_box.Text;
            int cursor = Item_Name_dropdown_box.SelectionStart;

            var filtered = _allTranslations
                .Where(x => x.Contains(search))
                .ToList();

            Item_Name_dropdown_box.DataSource = filtered;

            Item_Name_dropdown_box.Text = search;
            Item_Name_dropdown_box.SelectionStart = cursor;
            Item_Name_dropdown_box.SelectionLength = 0;

            Item_Name_dropdown_box.DroppedDown = true;

            _updating = false;
        }

        private void Item_Name_dropdown_box_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (Item_Name_dropdown_box.SelectedItem == null) return;

            Item_Name_input_box.Text = Item_Name_dropdown_box.SelectedItem.ToString();
            Item_Name_dropdown_box.Visible = false;

            int Item_id = (int)Translations.GetTranslationId(Item_Name_input_box.Text);
            Setup_listings_from_request(Item_id);
        }

        private void Item_Name_input_box_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;

                if (Item_Name_dropdown_box.SelectedItem != null)
                {
                    int Item_id = (int)Translations.GetTranslationId(Item_Name_dropdown_box.SelectedItem.ToString());
                    Setup_listings_from_request(Item_id);
                }
                else
                {
                    int Item_id = (int)Translations.GetTranslationId(Item_Name_input_box.Text);
                    Setup_listings_from_request(Item_id);
                }
            }
        }

        private void Item_Name_input_box_TextChanged(object sender, EventArgs e)
        {
            string search = Item_Name_input_box.Text;

            Item_Name_dropdown_box.BeginUpdate();

            Item_Name_dropdown_box.Items.Clear();

            foreach (var translation in _allTranslations)
            {
                if (translation.Contains(search))
                {
                    Item_Name_dropdown_box.Items.Add(translation);
                }
            }

            Item_Name_dropdown_box.EndUpdate();

            Item_Name_dropdown_box.Visible = Item_Name_dropdown_box.Items.Count > 0;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Private_universalis_v1
{
    public partial class Main_Window : Form
    {
        private void Items_Grid_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;

            uiUpdateTimer.Enabled = false;

            var row = Items_Grid.Rows[e.RowIndex];

            int Item_id = (int)row.Cells[nameof(Item_on_sale.item_id)].Value;

            Get_item_prices_and_show(Item_id);
        }

        private async void Request_per_server(object sender, EventArgs e)
        {
            if (sender is Button button)
            {
                string server_name = button.Text.ToLower();

                displayedListings.Clear();
                Display_listings_hashset.Clear();

                displayedHistory.Clear();
                Display_history_hashset.Clear();

                await Setup_listings_from_request(Lastest_item_id, server_name);
            }
        }

        private async Task Setup_listings_from_request(int Item_id, string Region = "europe")
        {
            try
            {
                var Response = await Get_listings(Region, Item_id);

                try
                {
                    List<Listing> Listings_request = Response.Listings;
                    
                    foreach (var item in Listings_request)
                    {
                        if (Display_listings_hashset.Add(item.listingID))
                        {
                            displayedListings.Add(item);
                        }
                    }

                    if (Stored_items_by_id.TryGetValue(Item_id, out Item value))
                    {
                        List<Listing> Listings = value.listings;

                        foreach (var item in Listings)
                        {
                            if (Display_listings_hashset.Add(item.listingID))
                            {
                                displayedListings.Add(item);
                            }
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

                try
                {
                    Fill_server_boxes(Response.Listings);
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

        private void Item_Name_input_box_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;

                if (Items_Listbox.SelectedItem != null)
                {
                    int Item_id = (int)Translations.GetTranslationId(Items_Listbox.SelectedItem.ToString());

                    Lastest_item_id = Item_id;

                    Get_item_prices_and_show(Item_id);
                }
                else
                {
                    int Item_id = (int)Translations.GetTranslationId(Item_Name_input_box.Text);

                    Lastest_item_id = Item_id;

                    Get_item_prices_and_show(Item_id);
                }
            }
        }

        private bool is_updating = false;

        private void Items_Listbox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (is_updating) return;
            if (Items_Listbox.SelectedItem == null) return;

            Item_Name_input_box.Text = Items_Listbox.SelectedItem.ToString();

            int Item_id = (int)Translations.GetTranslationId(Item_Name_input_box.Text);

            Lastest_item_id = Item_id;

            Get_item_prices_and_show(Item_id);
        }

        private void Item_Name_input_box_TextChanged(object sender, EventArgs e)
        {
            string search = Item_Name_input_box.Text;

            Items_Listbox.BeginUpdate();
            is_updating = true;

            Items_Listbox.DataSource = null;

            var filtered = _allTranslations
                .Where(x => x.Contains(search))
                .ToList();

            Items_Listbox.DataSource = filtered;

            Items_Listbox.EndUpdate();
            is_updating = false;
        }
    }
}

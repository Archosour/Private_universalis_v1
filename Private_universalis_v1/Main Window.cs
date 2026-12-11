using System.Windows.Forms;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;

namespace Private_universalis_v1
{
    public partial class Main_Window : Form
    {
        private BindingList<Item_on_sale> displayedItems { get; set; } = new();
        private BindingList<Listing> displayedListings { get; set; } = new();
        private BindingList<Recent_Sale> displayedHistory { get; set; } = new();

        private HashSet<Item> Display_items_hashset { get; set; } = new();
        private HashSet<Listing> Display_listings_hashset { get; set; } = new();
        private HashSet<Recent_Sale> Display_history_hashset { get; set; } = new();

        private bool Enable_live_update = true;

        public Main_Window()
        {
            InitializeComponent();

            Items_Grid.Columns.Clear();

            Listings_Grid.DataSource = displayedListings;
            Items_Grid.DataSource = displayedItems;
            Sales_Grid.DataSource = displayedHistory;

            Enable_live_update = true;

            Setup_datagrid<Item_on_sale>(Items_Grid);
            Setup_datagrid<Listing>(Listings_Grid);
            Setup_datagrid<Recent_Sale>(Sales_Grid);
        }

        public static void Setup_datagrid<T>(DataGridView dataGridView)
        {
            dataGridView.Columns.Clear();
            dataGridView.AutoGenerateColumns = false;

            typeof(DataGridView)
                .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(dataGridView, true);

            dataGridView.AutoSizeColumnsMode        = DataGridViewAutoSizeColumnsMode.None;
            dataGridView.AutoSizeRowsMode           = DataGridViewAutoSizeRowsMode.None;
            dataGridView.RowHeadersWidthSizeMode    = DataGridViewRowHeadersWidthSizeMode.DisableResizing;
            dataGridView.AllowUserToResizeRows      = false;
            dataGridView.DefaultCellStyle.WrapMode  = DataGridViewTriState.False;

            var properties = typeof(T).GetProperties();

            foreach (var property in properties)
            {
                var attribute = property.GetCustomAttribute<DataGridColumnAttribute>();

                if (attribute == null || attribute.Visible != true) continue;

                DataGridViewColumn column;

                // Boolean properties get checkbox columns
                if (property.PropertyType == typeof(bool) ||
                    property.PropertyType == typeof(bool?))
                {
                    column = new DataGridViewCheckBoxColumn
                    {
                        ThreeState = property.PropertyType == typeof(bool?),
                        TrueValue = true,
                        FalseValue = false,
                        IndeterminateValue = null
                    };
                }
                else
                {
                    column = new DataGridViewTextBoxColumn();
                }

                column.Name = property.Name;
                column.HeaderText = string.IsNullOrEmpty(attribute.Header)
                    ? property.Name
                    : attribute.Header;

                column.DataPropertyName = property.Name;
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;

                //if (attribute.Width > 0)
                //{
                //    column.Width = attribute.Width;
                //}
                //else
                //{
                //    column.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
                //}

                column.Width = attribute.Width > 0 ? attribute.Width : 120;

                dataGridView.Columns.Add(column);
            }
        }

        private void Update_item_grid()
        {
            if (Enable_live_update == false) return;

            foreach(var item in Stored_items_by_id)
            {
                if (Display_items_hashset.Add(item.Value)) {
                    displayedItems.Add(new() { item_id = item.Value.item_id, Names = Translations.Data[(int)item.Value.item_id], listings = item.Value.listings });
                }

                //if (!displayedItems.Any(x => x.item_id == item.Value.item_id))
                //{
                //    int? Item_id = item.Value.item_id;
                //
                //    if (Item_id == null) continue;
                //
                //    displayedItems.Add(new() { item_id = item.Value.item_id, Names = Translations.Data[(int)Item_id], listings = item.Value.listings });
                //}
            }

            if (Items_Grid.Rows.Count > 0)
            {
                Items_Grid.FirstDisplayedScrollingRowIndex = Items_Grid.Rows.Count - 1;
            }

            Items_Count_box.Text = Items_Grid.RowCount.ToString();
        }

        private void Update_sales_grid()
        {
            if (Enable_live_update == false) return;

            foreach (var item in Stored_sales_per_world)
            {
                foreach (var item2 in item.Value)
                {
                    if (Display_history_hashset.Add(item2))
                    {
                        displayedHistory.Add(item2);
                    }

                    //if (!displayedHistory.Any(x => x.timestamp == item2.timestamp))
                    //{
                    //    displayedHistory.Add(item2);
                    //}
                }
            }

            if (Sales_Grid.Rows.Count > 0)
            {
                Sales_Grid.FirstDisplayedScrollingRowIndex = Sales_Grid.Rows.Count - 1;
            }

            Sales_Count_box.Text = Sales_Grid.RowCount.ToString();
        }

        private void Update_listings_grid()
        {
            if (Enable_live_update == false) return;
            
            foreach (var Per_world in Stored_listings_per_world)
            {
                foreach (var item in Per_world.Value)
                {
                    if (Display_listings_hashset.Add(item))
                    {
                        displayedListings.Add(item);
                    }
                    //if (!displayedListings.Any(x => x.listingID == item.listingID))
                    //{
                    //    displayedListings.Add(item);
                    //}
                }
            }

            if (Listings_Grid.Rows.Count > 0)
            {
                Listings_Grid.FirstDisplayedScrollingRowIndex = Listings_Grid.Rows.Count - 1;
            }

            Listings_Count_box.Text = Listings_Grid.RowCount.ToString();
        }
    }
}

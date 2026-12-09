using System.Windows.Forms;
using System.ComponentModel;
using System.Linq;
using System.Reflection;

namespace Private_universalis_v1
{
    public partial class Main_Window : Form
    {
        private BindingList<Item_on_sale> displayedItems = new();
        private BindingList<Listing> displayedListings = new();
        private BindingList<Recent_Sale> displayedHistory = new();

        private bool Show_default_screen = true;

        private static class Names
        {
            public static string Name = "Name";
            public static string Id = "Id";
            public static string World = "World";
        }

        public Main_Window()
        {
            InitializeComponent();

            Items_Grid.Columns.Clear();

            Listings_Grid.DataSource = displayedListings;
            Items_Grid.DataSource = displayedItems;
            Sales_Grid.DataSource = displayedHistory;

            Show_default_screen = true;

            Setup_datagrid<Item_on_sale>(Items_Grid);
            Setup_datagrid<Listing>(Listings_Grid);
            Setup_datagrid<Recent_Sale>(Sales_Grid);
        }

        public static void Setup_datagrid<T>(DataGridView dataGridView)
        {
            dataGridView.Columns.Clear();
            dataGridView.AutoGenerateColumns = false;

            typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(dataGridView, true);

            dataGridView.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            dataGridView.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
            dataGridView.RowHeadersWidthSizeMode = DataGridViewRowHeadersWidthSizeMode.DisableResizing;
            dataGridView.AllowUserToResizeRows = false;
            dataGridView.DefaultCellStyle.WrapMode = DataGridViewTriState.False;

            var properties = typeof(T).GetProperties();

            foreach (var property in properties)
            {
                var attribute = property.GetCustomAttribute<DataGridColumnAttribute>();

                if (attribute == null || attribute.Visible == null || attribute.Visible == false)
                    continue;

                var column = new DataGridViewTextBoxColumn
                {
                    Name = property.Name,
                    HeaderText = string.IsNullOrEmpty(attribute.Header)
                        ? property.Name
                        : attribute.Header,

                    DataPropertyName = property.Name,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.None
                };

                if (attribute.Width > 0)
                {
                    column.Width = attribute.Width;
                }
                else
                {
                    column.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
                }

                dataGridView.Columns.Add(column);
            }
        }

        private void Update_item_grid()
        {
            if (Show_default_screen == false) return;

            foreach(var item in Stored_items_by_id)
            {
                if (!displayedItems.Any(x => x.item_id == item.Value.item_id))
                {
                    displayedItems.Add(new() { item_id = item.Value.item_id, Names = Translations.Data[item.Value.item_id], listings = item.Value.listings });
                }
            }

            if (Items_Grid.Rows.Count > 0)
            {
                Items_Grid.FirstDisplayedScrollingRowIndex = Items_Grid.Rows.Count - 1;
            }
        }

        private void Update_sales_grid()
        {
            if (Show_default_screen == false) return;

            foreach (var item in Stored_sales_per_world)
            {
                if (!displayedItems.Any(x => x.item_id == item.Key))
                {
                    displayedItems.Add(new()
                    {
                        item_id = item.Key,
                        Names = Translations.Data[item.Key],
                        sales = item.Value
                    });
                }
            }

            if (Sales_Grid.Rows.Count > 0)
            {
                Sales_Grid.FirstDisplayedScrollingRowIndex = Sales_Grid.Rows.Count - 1;
            }
        }

        private void Update_listings_grid()
        {
            if (Show_default_screen == false) return;
            
            foreach (var Per_world in Stored_listings_per_world)
            {
                foreach (var item in Per_world.Value)
                {
                    if (!displayedListings.Any(x => x.listingID == item.listingID))
                    {
                        displayedListings.Add(item);
                    }
                }
            }

            if (Listings_Grid.Rows.Count > 0)
            {
                Listings_Grid.FirstDisplayedScrollingRowIndex = Listings_Grid.Rows.Count - 1;
            }
        }
    }
}

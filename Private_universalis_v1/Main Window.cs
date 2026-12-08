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
        private BindingList<RecentHistory> displayedHistory = new();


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

            GenerateColumns<Item_on_sale>(Items_Grid);
            GenerateColumns<Listing>(Listings_Grid);
            GenerateColumns<RecentHistory>(Sales_Grid);
        }

        public static void GenerateColumns<T>(DataGridView dataGridView)
        {
            dataGridView.Columns.Clear();
            dataGridView.AutoGenerateColumns = false;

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
            foreach(var item in Stored_items_by_id)
            {
                if (!displayedItems.Any(x => x.item_id == item.Value.item_id))
                {
                    displayedItems.Add(new() { item_id = item.Value.item_id, Names = Translations.Data[item.Value.item_id], listings = item.Value.listings });
                }
            }
        }
    }
}

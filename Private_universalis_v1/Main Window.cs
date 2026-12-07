using System;
using System.Windows.Forms;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;

namespace Private_universalis_v1
{
    public partial class Main_Window : Form
    {
        private BindingList<Item_on_sale> displayedItems = new();
        private BindingList<Listing> displayedListings = new();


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

            GenerateColumns<Item_on_sale>(Items_Grid);
            GenerateColumns<Listing>(Listings_Grid);
        }

        public static void GenerateColumns<T>(DataGridView dataGridView)
        {
            dataGridView.Columns.Clear();
            dataGridView.AutoGenerateColumns = false;

            var properties = typeof(T).GetProperties();

            foreach (var property in properties)
            {
                var attribute = property.GetCustomAttribute<DataGridColumnAttribute>();

                if (attribute == null || !attribute.Visible)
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

        private void Items_Grid_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            var row = Items_Grid.Rows[e.RowIndex];
            int Item_id = (int)row.Cells[nameof(Item_on_sale.item_id)].Value;

            List<Listing> Listings = Stored_items_by_id[Item_id].listings;

            displayedListings.Clear();

            foreach (var item in Listings)
            {
                if (!displayedListings.Any(x => x.listingID == item.listingID))
                {
                    displayedListings.Add(item);
                }
            }
        }
    }
}

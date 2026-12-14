using System.Windows.Forms;
using System.ComponentModel;
using System.Reflection;
using System.Collections.Generic;
using System.Diagnostics;
using System.Collections.Concurrent;
using System;

#nullable enable

namespace Private_universalis_v1
{
    public partial class Main_Window : Form
    {
        private BindingList<Item_on_sale> displayedItems { get; set; } = new();
        private BindingList<Listing> displayedListings { get; set; } = new();
        private BindingList<Recent_Sale> displayedHistory { get; set; } = new();

        private BindingSource _itemsSource { get; set; } = new();
        private BindingSource _listingsSource { get; set; } = new();
        private BindingSource _salesSource { get; set; } = new();

        private HashSet<string> Display_items_hashset { get; set; } = new();
        private HashSet<string> Display_listings_hashset { get; set; } = new();
        private HashSet<string> Display_history_hashset { get; set; } = new();

        //private bool Enable_live_update { get; set; } = true;

        private readonly Timer uiUpdateTimer = new()
        {
            Interval = 250
        };

        private ConcurrentQueue<Item_on_sale> pendingItems { get; set; } = new();
        private ConcurrentQueue<Listing> pendingListings { get; set; } = new();
        private ConcurrentQueue<Recent_Sale> pendingSales { get; set; } = new();

        public Main_Window()
        {
            InitializeComponent();

            Items_Grid.Columns.Clear();

            _itemsSource.DataSource = displayedItems;
            _listingsSource.DataSource = displayedListings;
            _salesSource.DataSource = displayedHistory;

            Items_Grid.DataSource = _itemsSource;
            Listings_Grid.DataSource = _listingsSource;
            Sales_Grid.DataSource = _salesSource;

            //Enable_live_update = true;

            Setup_datagrid<Item_on_sale>(Items_Grid);
            Setup_datagrid<Listing>(Listings_Grid);
            Setup_datagrid<Recent_Sale>(Sales_Grid);

            uiUpdateTimer.Tick += UiUpdateTimer_Tick;
            uiUpdateTimer.Start();
        }

        private void UiUpdateTimer_Tick(object? sender, EventArgs e)
        {
            UpdateGridFromQueue(pendingItems, displayedItems, _itemsSource);
            UpdateGridFromQueue(pendingListings, displayedListings, _listingsSource);
            UpdateGridFromQueue(pendingSales, displayedHistory, _salesSource);

            UpdateRowCount(Items_Count_box, displayedItems);
            UpdateRowCount(Listings_Count_box, displayedListings);
            UpdateRowCount(Sales_Count_box, displayedHistory);
        }

        private void UpdateRowCount<T>(TextBox textBox, BindingList<T> displayedList)
        {
            textBox.Text = displayedList.Count.ToString("N0");
        }

        private void UpdateGridFromQueue<T>(ConcurrentQueue<T> queue, BindingList<T> displayedList, BindingSource source)
        {
            int added = 0;

            displayedList.RaiseListChangedEvents = false;

            try
            {
                while (added < 250 && queue.TryDequeue(out var item))
                {
                    displayedList.Add(item);
                    added++;
                }
            }
            finally
            {
                displayedList.RaiseListChangedEvents = true;
            }

            if (added > 0)
            {
                source.ResetBindings(false);
            }
        }

        private void RestoreAllLiveData()
        {
            // Restore listings
            displayedListings.RaiseListChangedEvents = false;

            try
            {
                displayedListings.Clear();
                Display_listings_hashset.Clear();

                foreach (var world in Stored_listings_per_world.Values)
                {
                    foreach (var listing in world)
                    {
                        if (listing == null || listing.listingID == null) continue;

                        if (Display_listings_hashset.Add(listing.listingID))
                        {
                            displayedListings.Add(listing);
                        }
                    }
                }
            }
            finally
            {
                displayedListings.RaiseListChangedEvents = true;
            }

            _listingsSource.ResetBindings(false);


            // Restore sales
            displayedHistory.RaiseListChangedEvents = false;

            try
            {
                displayedHistory.Clear();
                Display_history_hashset.Clear();

                foreach (var world in Stored_sales_per_world.Values)
                {
                    foreach (var sale in world)
                    {
                        string key = $"{sale.item_id}{sale.timestamp}{sale.worldID}";

                        if (Display_history_hashset.Add(key))
                        {
                            displayedHistory.Add(sale);
                        }
                    }
                }
            }
            finally
            {
                displayedHistory.RaiseListChangedEvents = true;
            }

            _salesSource.ResetBindings(false);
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

                column.Width = attribute.Width > 0 ? attribute.Width : 120;

                dataGridView.Columns.Add(column);
            }
        }

        private void Update_item_grid()
        {
            if (!uiUpdateTimer.Enabled) return;

            var sw = Stopwatch.StartNew();

            displayedItems.RaiseListChangedEvents = false;

            try
            {
                foreach (var item in Stored_items_by_id)
                {
                    if (Display_items_hashset.Add(item.Value.item_id.ToString()))
                    {
                        int? itemId = item.Value.item_id;

                        if (itemId == null) continue;

                        displayedItems.Add(new Item_on_sale()
                        {
                            item_id = item.Value.item_id,
                            Names = Translations.Data[(int)itemId],
                            listings = item.Value.listings
                        });
                    }
                }
            }
            finally
            {
                displayedItems.RaiseListChangedEvents = true;

                _itemsSource.ResetBindings(false);
            }

            Items_Count_box.Text = displayedItems.Count.ToString();

            sw.Stop();

            Debug.WriteLine($"Items update: {sw.ElapsedMilliseconds} ms");
        }

        private void Update_sales_grid()
        {
            if (!uiUpdateTimer.Enabled) return;

            var sw = Stopwatch.StartNew();

            displayedHistory.RaiseListChangedEvents = false;

            try
            {
                foreach (var item in Stored_sales_per_world)
                {
                    foreach (var item2 in item.Value)
                    {
                        if (Display_history_hashset.Add($"{item2.item_id}{item2.timestamp}{item2.worldID}"))
                        {
                            displayedHistory.Add(item2);
                        }
                    }
                }
            }
            finally
            {
                displayedHistory.RaiseListChangedEvents = true;

                _salesSource.ResetBindings(false);
            }

            Sales_Count_box.Text = displayedHistory.Count.ToString();

            sw.Stop();

            Debug.WriteLine($"sales update: {sw.ElapsedMilliseconds} ms");
        }

        private void Update_listings_grid()
        {
            if (!uiUpdateTimer.Enabled) return;

            var sw = Stopwatch.StartNew();

            displayedListings.RaiseListChangedEvents = false;

            try
            {
                foreach (var Per_world in Stored_listings_per_world)
                {
                    foreach (var item in Per_world.Value)
                    {
                        if (item == null || item.listingID == null) continue;

                        if (Display_listings_hashset.Add(item.listingID))
                        {
                            displayedListings.Add(item);
                        }
                    }
                }
            }
            finally
            {
                displayedListings.RaiseListChangedEvents = true;
                _listingsSource.ResetBindings(false);
            }

            Listings_Count_box.Text = displayedListings.Count.ToString();

            sw.Stop();

            Debug.WriteLine($"listings update: {sw.ElapsedMilliseconds} ms");
        }
    }
}

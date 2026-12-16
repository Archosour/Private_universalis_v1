using System.Windows.Forms;
using System.ComponentModel;
using System.Reflection;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System;
using System.Linq;
using System.Diagnostics;

#nullable enable

namespace Private_universalis_v1
{
    public partial class Main_Window : Form
    {
        private BindingList<Item_on_sale> displayedItems { get; set; } = [];
        private BindingList<Listing> displayedListings { get; set; } = [];
        private BindingList<Recent_Sale> displayedHistory { get; set; } = [];

        private BindingSource _itemsSource { get; set; } = [];
        private BindingSource _listingsSource { get; set; } = [];
        private BindingSource _salesSource { get; set; } = [];

        private HashSet<string> Display_items_hashset { get; set; } = [];
        private HashSet<string> Display_listings_hashset { get; set; } = [];
        private HashSet<string> Display_history_hashset { get; set; } = [];

        private readonly Timer uiUpdateTimer = new()
        {
            Interval = 250
        };

        private ConcurrentQueue<Item_on_sale> pendingItems { get; set; } = new();
        private ConcurrentQueue<Listing> pendingListings { get; set; } = new();
        private ConcurrentQueue<Recent_Sale> pendingSales { get; set; } = new();

        private List<string> _allTranslations;
        private bool _updating;

        public static class Server_Names
        {
            public const string lich = "lich";
            public const string alpha = "alpha";
            public const string odin = "odin";
            public const string phoenix = "phoenix";
            public const string raiden = "raiden";
            public const string shiva = "shiva";
            public const string twintania = "twintania";
            public const string zodiark = "zodiark";
            public const string cerberus = "cerberus";
            public const string louisoix = "louisoix";
            public const string moogle = "moogle";
            public const string omega = "omega";
            public const string phantom = "phantom";
            public const string ragnarok = "ragnarok";
            public const string sagittarius = "sagittarius";
            public const string spriggan = "spriggan";
            public const string adamantoise = "adamantoise";
            public const string cactuar = "cactuar";
            public const string faerie = "faerie";
            public const string gilgamesh = "gilgamesh";
            public const string jenova = "jenova";
            public const string midgardsormr = "midgardsormr";
            public const string sargatanas = "sargatanas";
            public const string siren = "siren";
        }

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

            Setup_datagrid<Item_on_sale>(Items_Grid);
            Setup_datagrid<Listing>(Listings_Grid);
            Setup_datagrid<Recent_Sale>(Sales_Grid);

            uiUpdateTimer.Tick += UiUpdateTimer_Tick;
            uiUpdateTimer.Start();

            _allTranslations = Translations.Data.Values.Select(t => t.En.ToLower()).OrderBy(x => x).ToList();

            Item_Name_dropdown_box.DropDownStyle = ComboBoxStyle.DropDownList;
            Item_Name_dropdown_box.AutoCompleteMode = AutoCompleteMode.None;
        }

        private Dictionary<string, int> Cheapest_listings_default = new()
        {
            // Europe - Light
            {"lich", int.MaxValue},
            {"alpha", int.MaxValue},
            {"odin", int.MaxValue},
            {"phoenix", int.MaxValue},
            {"raiden", int.MaxValue},
            {"shiva", int.MaxValue},
            {"twintania", int.MaxValue},
            {"zodiark", int.MaxValue},

            // Europe - Chaos
            {"cerberus", int.MaxValue},
            {"louisoix", int.MaxValue},
            {"moogle", int.MaxValue},
            {"omega", int.MaxValue},
            {"phantom", int.MaxValue},
            {"ragnarok", int.MaxValue},
            {"sagittarius", int.MaxValue},
            {"spriggan", int.MaxValue},

            // US - Aether
            {Server_Names.adamantoise, int.MaxValue},
            {Server_Names.cactuar, int.MaxValue},
            {Server_Names.faerie, int.MaxValue},
            {Server_Names.gilgamesh, int.MaxValue},
            {Server_Names.jenova, int.MaxValue},
            {Server_Names.midgardsormr, int.MaxValue},
            {Server_Names.sargatanas, int.MaxValue},
            {Server_Names.siren, int.MaxValue},
        };

        private Dictionary<string, int> Cheapest_listings = [];

        private void Fill_server_boxes(List<Listing> Listings)
        {
            Cheapest_listings.Clear();
            foreach (var server in Cheapest_listings_default) {
                Cheapest_listings.Add(server.Key, server.Value);
            }
            
            foreach (Listing listing in Listings)
            {
                if (listing.pricePerUnit == null) continue;

                try
                {
                    if (listing.pricePerUnit < Cheapest_listings[listing.worldName.ToLower()])
                    {
                        try
                        {
                            Cheapest_listings[listing.worldName.ToLower()] = (int)listing.pricePerUnit;
                        }
                        catch (Exception ex)
                        {
                            //Debug.WriteLine(ex);
                        }
                    }
                }
                catch (Exception ex)
                {
                    //Debug.WriteLine(ex);
                }

                switch (listing.worldName.ToLower())
                {
                    case "lich":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Lich_Box.Text = Cheapest_listings["lich"].ToString();
                        }
                        break;
                    case "alpha":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Alpha_Box.Text = Cheapest_listings["alpha"].ToString();
                        }
                        break;
                    case "odin":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Odin_Box.Text = Cheapest_listings["odin"].ToString();
                        }
                        break;
                    case "phoenix":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Phoenix_Box.Text = Cheapest_listings["phoenix"].ToString();
                        }
                        break;
                    case "raiden":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Raiden_Box.Text = Cheapest_listings["raiden"].ToString();
                        }
                        break;
                    case "shiva":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Shiva_Box.Text = Cheapest_listings["shiva"].ToString();
                        }
                        break;
                    case "twintania":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Twintania_Box.Text = Cheapest_listings["twintania"].ToString();
                        }
                        break;
                    case "zodiark":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Zodiark_Box.Text = Cheapest_listings["zodiark"].ToString();
                        }
                        break;
                    case "cerberus":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Cerberus_Box.Text = Cheapest_listings["cerberus"].ToString();
                        }
                        break;
                    case "louisoix":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Louisoix_Box.Text = Cheapest_listings["louisoix"].ToString();
                        }
                        break;
                    case "moogle":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Moogle_Box.Text = Cheapest_listings["moogle"].ToString();
                        }
                        break;
                    case "omega":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Omega_Box.Text = Cheapest_listings["omega"].ToString();
                        }
                        break;
                    case "phantom":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Phantom_Box.Text = Cheapest_listings["phantom"].ToString();
                        }
                        break;
                    case "ragnarok":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Ragnarok_Box.Text = Cheapest_listings["ragnarok"].ToString();
                        }
                        break;
                    case "sagittarius":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Sagittarius_Box.Text = Cheapest_listings["sagittarius"].ToString();
                        }
                        break;
                    case "spriggan":
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Spriggan_Box.Text = Cheapest_listings["spriggan"].ToString();
                        }
                        break;
                    case Server_Names.adamantoise:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Adamantoise_Box.Text = Cheapest_listings[Server_Names.adamantoise].ToString();
                        }
                        break;
                    case Server_Names.cactuar:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Cactuar_Box.Text = Cheapest_listings[Server_Names.cactuar].ToString();
                        }
                        break;
                    case Server_Names.faerie:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Faerie_Box.Text = Cheapest_listings[Server_Names.faerie].ToString();
                        }
                        break;
                    case Server_Names.gilgamesh:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Gilgamesh_Box.Text = Cheapest_listings[Server_Names.gilgamesh].ToString();
                        }
                        break;
                    case Server_Names.jenova:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Jenova_Box.Text = Cheapest_listings[Server_Names.jenova].ToString();
                        }
                        break;
                    case Server_Names.midgardsormr:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Midgardsormr_Box.Text = Cheapest_listings[Server_Names.midgardsormr].ToString();
                        }
                        break;
                    case Server_Names.sargatanas:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Sargatanas_Box.Text = Cheapest_listings[Server_Names.sargatanas].ToString();
                        }
                        break;
                    case Server_Names.siren:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Siren_Box.Text = Cheapest_listings[Server_Names.siren].ToString();
                        }
                        break;
                }
            }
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

    }
}

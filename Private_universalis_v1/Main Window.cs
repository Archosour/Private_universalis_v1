using System.Windows.Forms;
using System.ComponentModel;
using System.Reflection;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System;
using System.Linq;
using System.Diagnostics;
using System.Drawing;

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

        private HashSet<string> Display_listings_hashset { get; set; } = [];
        private HashSet<string> Display_history_hashset { get; set; } = [];

        private readonly Timer uiUpdateTimer = new()
        {
            Interval = 250
        };

        private ConcurrentQueue<Item_on_sale> pendingItems { get; set; } = new();
        private ConcurrentQueue<Listing> pendingListings { get; set; } = new();
        private ConcurrentQueue<Recent_Sale> pendingSales { get; set; } = new();

        private readonly List<string> _allTranslations;

        private int Lastest_item_id = -1;

        public static class Server_Names
        {
            public const string Lich = "lich";
            public const string Alpha = "alpha";
            public const string Odin = "odin";
            public const string Phoenix = "phoenix";
            public const string Raiden = "raiden";
            public const string Shiva = "shiva";
            public const string Twintania = "twintania";
            public const string Zodiark = "zodiark";
            public const string Cerberus = "cerberus";
            public const string Louisoix = "louisoix";
            public const string Moogle = "moogle";
            public const string Omega = "omega";
            public const string Phantom = "phantom";
            public const string Ragnarok = "ragnarok";
            public const string Sagittarius = "sagittarius";
            public const string Spriggan = "spriggan";
            public const string Adamantoise = "adamantoise";
            public const string Cactuar = "cactuar";
            public const string Faerie = "faerie";
            public const string Gilgamesh = "gilgamesh";
            public const string Jenova = "jenova";
            public const string Midgardsormr = "midgardsormr";
            public const string Sargatanas = "sargatanas";
            public const string Siren = "siren";
            public const string Behemoth = "behemoth";
            public const string Excalibur = "excalibur";
            public const string Exodus = "exodus";
            public const string Famfrit = "famfrit";
            public const string Hyperion = "hyperion";
            public const string Lamia = "lamia";
            public const string Leviathan = "leviathan";
            public const string Ultros = "ultros";
            public const string Balmung = "balmung";
            public const string Brynhildr = "brynhildr";
            public const string Coeurl = "coeurl";
            public const string Diabolos = "diabolos";
            public const string Goblin = "goblin";
            public const string Malboro = "malboro";
            public const string Mateus = "mateus";
            public const string Zalera = "zalera";
            public const string Cuchulainn = "cuchulainn";
            public const string Golem = "golem";
            public const string Halicarnassus = "halicarnassus";
            public const string Kraken = "kraken";
            public const string Maduin = "maduin";
            public const string Marilith = "marilith";
            public const string Rafflesia = "rafflesia";
            public const string Seraph = "seraph";
            public const string Bismarck = "bismarck";
            public const string Ravana = "ravana";
            public const string Sephirot = "sephirot";
            public const string Sophia = "sophia";
            public const string Zurvan = "zurvan";

            public static bool Contains(string value)
            {
                return typeof(Server_Names)
                    .GetFields(System.Reflection.BindingFlags.Public |
                               System.Reflection.BindingFlags.Static |
                               System.Reflection.BindingFlags.FlattenHierarchy)
                    .Any(f => f.IsLiteral && f.GetValue(null)?.ToString() == value);
            }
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
            _allTranslations.RemoveAll(x => x == string.Empty);

            is_updating = true;
            Items_Listbox.DataSource = _allTranslations;
            is_updating = false;

            foreach(var control in Controls)
            {
                if (control is Button button)
                {
                    if (Server_Names.Contains(button.Text.ToLower()))
                    {
                        button.Click += new EventHandler(this.Request_per_server);
                    }
                }
            }
        }

        private readonly Dictionary<string, int> Cheapest_listings_default = new()
        {
            // Europe - Light
            {Server_Names.Lich, int.MaxValue},
            {Server_Names.Alpha, int.MaxValue},
            {Server_Names.Odin, int.MaxValue},
            {Server_Names.Phoenix, int.MaxValue},
            {Server_Names.Raiden, int.MaxValue},
            {Server_Names.Shiva, int.MaxValue},
            {Server_Names.Twintania, int.MaxValue},
            {Server_Names.Zodiark, int.MaxValue},

            // Europe - Chaos
            {Server_Names.Cerberus, int.MaxValue},
            {Server_Names.Louisoix, int.MaxValue},
            {Server_Names.Moogle, int.MaxValue},
            {Server_Names.Omega, int.MaxValue},
            {Server_Names.Phantom, int.MaxValue},
            {Server_Names.Ragnarok, int.MaxValue},
            {Server_Names.Sagittarius, int.MaxValue},
            {Server_Names.Spriggan, int.MaxValue},

            // US - Aether
            {Server_Names.Adamantoise, int.MaxValue},
            {Server_Names.Cactuar, int.MaxValue},
            {Server_Names.Faerie, int.MaxValue},
            {Server_Names.Gilgamesh, int.MaxValue},
            {Server_Names.Jenova, int.MaxValue},
            {Server_Names.Midgardsormr, int.MaxValue},
            {Server_Names.Sargatanas, int.MaxValue},
            {Server_Names.Siren, int.MaxValue},

            // US - Primal
            {Server_Names.Behemoth, int.MaxValue},
            {Server_Names.Excalibur, int.MaxValue},
            {Server_Names.Exodus, int.MaxValue},
            {Server_Names.Famfrit, int.MaxValue},
            {Server_Names.Hyperion, int.MaxValue},
            {Server_Names.Lamia, int.MaxValue},
            {Server_Names.Leviathan, int.MaxValue},
            {Server_Names.Ultros, int.MaxValue},

            // US - Crystal
            {Server_Names.Balmung, int.MaxValue},
            {Server_Names.Brynhildr, int.MaxValue},
            {Server_Names.Coeurl, int.MaxValue},
            {Server_Names.Diabolos, int.MaxValue},
            {Server_Names.Goblin, int.MaxValue},
            {Server_Names.Malboro, int.MaxValue},
            {Server_Names.Mateus, int.MaxValue},
            {Server_Names.Zalera, int.MaxValue},

            // US - Dynamis
            {Server_Names.Cuchulainn, int.MaxValue},
            {Server_Names.Golem, int.MaxValue},
            {Server_Names.Halicarnassus, int.MaxValue},
            {Server_Names.Kraken, int.MaxValue},
            {Server_Names.Maduin, int.MaxValue},
            {Server_Names.Marilith, int.MaxValue},
            {Server_Names.Rafflesia, int.MaxValue},
            {Server_Names.Seraph, int.MaxValue},

            // Oceania - Materia
            {Server_Names.Bismarck, int.MaxValue},
            {Server_Names.Ravana, int.MaxValue},
            {Server_Names.Sephirot, int.MaxValue},
            {Server_Names.Sophia, int.MaxValue},
            {Server_Names.Zurvan, int.MaxValue},
        };

        private readonly Dictionary<string, int> Cheapest_listings = [];

        private async void Get_item_prices_and_show(int Item_id)
        {
            Clear_price_boxes();

            try
            {
                displayedListings.Clear();
                Display_listings_hashset.Clear();

                displayedHistory.Clear();
                Display_history_hashset.Clear();

                await Setup_listings_from_request(Item_id);
                await Setup_listings_from_request(Item_id, "north-america");
                await Setup_listings_from_request(Item_id, "oceania");
            }
            finally
            {
                Highlight_cheapest();
            }
        }

        private void Clear_price_boxes()
        {
            foreach(var control in Controls)
            {
                if (control is TextBox Text_box)
                {
                    if (Text_box.Tag == null) continue;
                    if ((string)Text_box.Tag == "Price")
                    {
                        Text_box.Text = string.Empty;
                        Text_box.BackColor = Color.White;
                    }
                }
            }
        }

        private void Highlight_cheapest()
        {
            TextBox Cheapest_price = new()
            {
                Text = int.MaxValue.ToString(),
            };

            foreach (var control in Controls)
            {
                if (control is TextBox Text_box)
                {
                    if (Text_box.Tag == null) continue;
                    if ((string)Text_box.Tag == "Price")
                    {
                        if (int.TryParse(Text_box.Text, out int price))
                        {
                            if (price < int.Parse(Cheapest_price.Text))
                            {
                                Cheapest_price = Text_box;
                            }
                        }
                    }
                }
            }

            Cheapest_price.BackColor = Color.LightGreen;
        }

        private void Fill_server_boxes(List<Listing> Listings)
        {
            Cheapest_listings.Clear();
            foreach (var server in Cheapest_listings_default) {
                Cheapest_listings.Add(server.Key, server.Value);
            }

            foreach (Listing listing in Listings)
            {
                if (listing.pricePerUnit == null) continue;
                if (listing.worldID == null) continue;

                try
                {
                    if (listing.pricePerUnit < Cheapest_listings[listing.worldName!.ToLower()])
                    {
                        try
                        {
                            Cheapest_listings[listing.worldName.ToLower()] = (int)listing.pricePerUnit;
                        }
                        catch (Exception)
                        {
                            Debug.WriteLine(listing.worldName);
                        }
                    }
                }
                catch (Exception)
                {
                    Debug.WriteLine(listing.worldName);
                }

                switch (listing.worldName!.ToLower())
                {
                    case Server_Names.Lich:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Lich_Box.Text = Cheapest_listings[Server_Names.Lich].ToString();
                        }
                        break;

                    case Server_Names.Alpha:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Alpha_Box.Text = Cheapest_listings[Server_Names.Alpha].ToString();
                        }
                        break;

                    case Server_Names.Odin:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Odin_Box.Text = Cheapest_listings[Server_Names.Odin].ToString();
                        }
                        break;

                    case Server_Names.Phoenix:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Phoenix_Box.Text = Cheapest_listings[Server_Names.Phoenix].ToString();
                        }
                        break;

                    case Server_Names.Raiden:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Raiden_Box.Text = Cheapest_listings[Server_Names.Raiden].ToString();
                        }
                        break;

                    case Server_Names.Shiva:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Shiva_Box.Text = Cheapest_listings[Server_Names.Shiva].ToString();
                        }
                        break;

                    case Server_Names.Twintania:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Twintania_Box.Text = Cheapest_listings[Server_Names.Twintania].ToString();
                        }
                        break;

                    case Server_Names.Zodiark:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Zodiark_Box.Text = Cheapest_listings[Server_Names.Zodiark].ToString();
                        }
                        break;

                    case Server_Names.Cerberus:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Cerberus_Box.Text = Cheapest_listings[Server_Names.Cerberus].ToString();
                        }
                        break;

                    case Server_Names.Louisoix:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Louisoix_Box.Text = Cheapest_listings[Server_Names.Louisoix].ToString();
                        }
                        break;

                    case Server_Names.Moogle:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Moogle_Box.Text = Cheapest_listings[Server_Names.Moogle].ToString();
                        }
                        break;

                    case Server_Names.Omega:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Omega_Box.Text = Cheapest_listings[Server_Names.Omega].ToString();
                        }
                        break;

                    case Server_Names.Phantom:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Phantom_Box.Text = Cheapest_listings[Server_Names.Phantom].ToString();
                        }
                        break;

                    case Server_Names.Ragnarok:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Ragnarok_Box.Text = Cheapest_listings[Server_Names.Ragnarok].ToString();
                        }
                        break;

                    case Server_Names.Sagittarius:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Sagittarius_Box.Text = Cheapest_listings[Server_Names.Sagittarius].ToString();
                        }
                        break;

                    case Server_Names.Spriggan:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Spriggan_Box.Text = Cheapest_listings[Server_Names.Spriggan].ToString();
                        }
                        break;

                    case Server_Names.Adamantoise:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Adamantoise_Box.Text = Cheapest_listings[Server_Names.Adamantoise].ToString();
                        }
                        break;

                    case Server_Names.Cactuar:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Cactuar_Box.Text = Cheapest_listings[Server_Names.Cactuar].ToString();
                        }
                        break;

                    case Server_Names.Faerie:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Faerie_Box.Text = Cheapest_listings[Server_Names.Faerie].ToString();
                        }
                        break;

                    case Server_Names.Gilgamesh:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Gilgamesh_Box.Text = Cheapest_listings[Server_Names.Gilgamesh].ToString();
                        }
                        break;

                    case Server_Names.Jenova:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Jenova_Box.Text = Cheapest_listings[Server_Names.Jenova].ToString();
                        }
                        break;

                    case Server_Names.Midgardsormr:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Midgardsormr_Box.Text = Cheapest_listings[Server_Names.Midgardsormr].ToString();
                        }
                        break;

                    case Server_Names.Sargatanas:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Sargatanas_Box.Text = Cheapest_listings[Server_Names.Sargatanas].ToString();
                        }
                        break;

                    case Server_Names.Siren:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Siren_Box.Text = Cheapest_listings[Server_Names.Siren].ToString();
                        }
                        break;

                    case Server_Names.Behemoth:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Behemoth_Box.Text = Cheapest_listings[Server_Names.Behemoth].ToString();
                        }
                        break;

                    case Server_Names.Excalibur:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Excalibur_Box.Text = Cheapest_listings[Server_Names.Excalibur].ToString();
                        }
                        break;

                    case Server_Names.Exodus:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Exodus_Box.Text = Cheapest_listings[Server_Names.Exodus].ToString();
                        }
                        break;

                    case Server_Names.Famfrit:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Famfrit_Box.Text = Cheapest_listings[Server_Names.Famfrit].ToString();
                        }
                        break;

                    case Server_Names.Hyperion:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Hyperion_Box.Text = Cheapest_listings[Server_Names.Hyperion].ToString();
                        }
                        break;

                    case Server_Names.Lamia:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Lamia_Box.Text = Cheapest_listings[Server_Names.Lamia].ToString();
                        }
                        break;

                    case Server_Names.Leviathan:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Leviathan_Box.Text = Cheapest_listings[Server_Names.Leviathan].ToString();
                        }
                        break;

                    case Server_Names.Ultros:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Ultros_Box.Text = Cheapest_listings[Server_Names.Ultros].ToString();
                        }
                        break;

                    case Server_Names.Balmung:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Balmung_Box.Text = Cheapest_listings[Server_Names.Balmung].ToString();
                        }
                        break;

                    case Server_Names.Brynhildr:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Brynhildr_Box.Text = Cheapest_listings[Server_Names.Brynhildr].ToString();
                        }
                        break;

                    case Server_Names.Coeurl:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Coeurl_Box.Text = Cheapest_listings[Server_Names.Coeurl].ToString();
                        }
                        break;

                    case Server_Names.Diabolos:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Diabolos_Box.Text = Cheapest_listings[Server_Names.Diabolos].ToString();
                        }
                        break;

                    case Server_Names.Goblin:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Goblin_Box.Text = Cheapest_listings[Server_Names.Goblin].ToString();
                        }
                        break;

                    case Server_Names.Malboro:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Malboro_Box.Text = Cheapest_listings[Server_Names.Malboro].ToString();
                        }
                        break;

                    case Server_Names.Mateus:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Mateus_Box.Text = Cheapest_listings[Server_Names.Mateus].ToString();
                        }
                        break;

                    case Server_Names.Zalera:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Zalera_Box.Text = Cheapest_listings[Server_Names.Zalera].ToString();
                        }
                        break;

                    case Server_Names.Cuchulainn:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Cuchulainn_Box.Text = Cheapest_listings[Server_Names.Cuchulainn].ToString();
                        }
                        break;

                    case Server_Names.Golem:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Golum_Box.Text = Cheapest_listings[Server_Names.Golem].ToString();
                        }
                        break;

                    case Server_Names.Halicarnassus:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Halicarnassus_Box.Text = Cheapest_listings[Server_Names.Halicarnassus].ToString();
                        }
                        break;

                    case Server_Names.Kraken:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Kraken_Box.Text = Cheapest_listings[Server_Names.Kraken].ToString();
                        }
                        break;

                    case Server_Names.Maduin:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Maduin_Box.Text = Cheapest_listings[Server_Names.Maduin].ToString();
                        }
                        break;

                    case Server_Names.Marilith:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Marilith_Box.Text = Cheapest_listings[Server_Names.Marilith].ToString();
                        }
                        break;

                    case Server_Names.Rafflesia:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Rafflesia_Box.Text = Cheapest_listings[Server_Names.Rafflesia].ToString();
                        }
                        break;

                    case Server_Names.Seraph:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Seraph_Box.Text = Cheapest_listings[Server_Names.Seraph].ToString();
                        }
                        break;

                    case Server_Names.Bismarck:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Bismarck_Box.Text = Cheapest_listings[Server_Names.Bismarck].ToString();
                        }
                        break;

                    case Server_Names.Ravana:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Ravana_Box.Text = Cheapest_listings[Server_Names.Ravana].ToString();
                        }
                        break;

                    case Server_Names.Sephirot:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Sephirot_Box.Text = Cheapest_listings[Server_Names.Sephirot].ToString();
                        }
                        break;

                    case Server_Names.Sophia:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Sophia_Box.Text = Cheapest_listings[Server_Names.Sophia].ToString();
                        }
                        break;

                    case Server_Names.Zurvan:
                        if (listing.pricePerUnit < int.MaxValue)
                        {
                            Zurvan_Box.Text = Cheapest_listings[Server_Names.Zurvan].ToString();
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

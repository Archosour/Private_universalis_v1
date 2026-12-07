using System;
using System.Windows.Forms;
using System.ComponentModel;

namespace Private_universalis_v1
{
    public partial class Main_Window : Form
    {
        private BindingList<Item> displayedItems = new();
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

            //Items_Grid.DataSource = displayedListings;
            Items_Grid.DataSource = displayedItems;

            Items_Grid.Columns[nameof(Item.Names)].Visible = false;
            Items_Grid.Columns[nameof(Item.name)].Width = 300;
            Items_Grid.Columns[nameof(Item.item_id)].Width = 50;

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
    }


}

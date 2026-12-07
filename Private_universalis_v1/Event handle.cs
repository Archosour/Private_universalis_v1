using System;
using System.Windows.Forms;

namespace Private_universalis_v1
{
    public partial class Main_Window : Form
    {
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

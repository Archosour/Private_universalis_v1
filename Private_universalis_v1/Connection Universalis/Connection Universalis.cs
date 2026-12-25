using MongoDB.Bson.Serialization;
using MongoDB.Bson;
using System;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Private_universalis_v1
{
    public partial class Main_Window
    {
        private ClientWebSocket ws;
        private CancellationTokenSource cts;

        private readonly bool Run_max_load = true;

        private async Task ConnectWebSocket()
        {
            const string addr = "wss://universalis.app/api/ws";

            ws = new ClientWebSocket();
            cts = new CancellationTokenSource();

            try
            {
                await ws.ConnectAsync(new Uri(addr), cts.Token).ConfigureAwait(false);

                LogMessage("Connection opened.");

                string[] channels;
                
                if (Run_max_load)
                {
                    channels = [
                        "listings/add",
                        "sales/add",
                        "listings/remove",
                        "sales/remove"
                    ];
                }
                else
                {
                    channels = [
                        "listings/add{world=36}",
                        "sales/add{world=36}"
                    ];
                }

                foreach (var channel in channels)
                {
                    var subscribeMessage = new BsonDocument
                    {
                        { "event", "subscribe" },
                        { "channel", channel }
                    };

                    await ws.SendAsync(
                        new ArraySegment<byte>(subscribeMessage.ToBson()),
                        WebSocketMessageType.Binary,
                        true,
                        cts.Token
                    ).ConfigureAwait(false);
                }

                // Start receiving messages
                await ReceiveMessages();
            }
            catch (OperationCanceledException)
            {
                LogMessage("Connection cancelled.");
            }
            catch (Exception ex)
            {
                LogMessage("Error: " + ex.Message);
            }
            finally
            {
                if (ws != null)
                {
                    try
                    {
                        ws.Dispose();
                    }
                    catch
                    {
                        // Ignore disposal errors
                    }

                    ws = null;
                }

                cts?.Dispose();
                cts = null;

                LogMessage("Connection closed.");
            }
        }

        private async Task ReceiveMessages()
        {
            byte[] buffer = new byte[8192];

            while (ws != null && ws.State == WebSocketState.Open)
            {
                using var ms = new System.IO.MemoryStream();

                WebSocketReceiveResult result;

                do
                {
                    result = await ws.ReceiveAsync(
                        new ArraySegment<byte>(buffer),
                        cts.Token
                    ).ConfigureAwait(false);

                    if (result.MessageType == WebSocketMessageType.Close)
                        return;

                    ms.Write(buffer, 0, result.Count);

                } while (!result.EndOfMessage);

                if (result.MessageType == WebSocketMessageType.Binary)
                {
                    var message = BsonSerializer.Deserialize<BsonDocument>(
                        ms.ToArray()
                    );

                    Parse_incomming_message(message);
                }
                else if (result.MessageType == WebSocketMessageType.Text)
                {
                    LogMessage(Encoding.UTF8.GetString(ms.ToArray()));
                }
            }
        }

        private void Parse_incomming_message(BsonDocument Message)
        {
            string eventType = Message.GetValue("event", "").AsString;

            string JSON_string = Message.ToJson();

            switch (eventType)
            {
                case "listings/add":
                    LogMessage("Listings received");
                    Handle_listing_message(Message);
                    break;

                case "sales/add":
                    LogMessage("Sales received");
                    Handle_sales_message(Message);
                    break;

                case "listings/remove":

                    break;
                case "sales/remove":

                    break;
            }
        }

        private void Handle_sales_message(BsonDocument Message)
        {
            string JSON_string = Message.ToJson();

            try
            {
                Root_Sales sales = Newtonsoft.Json.JsonConvert.DeserializeObject<Root_Sales>(JSON_string);
                
                foreach (var item in sales.sales)
                {
                    item.item_id = sales.item;
                }
                
                Handle_sales(sales);
            }
            catch (Exception ex)
            {
                LogMessage("Sales parsing error: " + ex.Message);
            }
        }

        private void Handle_listing_message(BsonDocument Message)
        {
            string JSON_string = Message.ToJson();

            try
            {
                Root_Listings listings = Newtonsoft.Json.JsonConvert.DeserializeObject<Root_Listings>(JSON_string);

                foreach (var item in listings.listings)
                {
                    item.itemID = listings.item;
                }

                Handle_items(listings);
                Handle_lisings(listings);
            }
            catch { }
        }

        private void LogMessage(string message)
        {
            if (rtbMessages.InvokeRequired)
            {
                rtbMessages.Invoke(new Action(() => LogMessage(message)));
                return;
            }

            rtbMessages.AppendText(
                $"[{DateTime.Now:HH:mm:ss}] {message} \r\n"
            );

            rtbMessages.SelectionStart = rtbMessages.TextLength;
            rtbMessages.ScrollToCaret();
        }
    }
}

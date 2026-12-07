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

        private async Task ConnectWebSocket()
        {
            const string addr = "wss://universalis.app/api/ws";

            ws = new ClientWebSocket();
            cts = new CancellationTokenSource();

            try
            {
                await ws.ConnectAsync(new Uri(addr), cts.Token);

                LogMessage("Connection opened.");

                // Subscribe to listings/add
                var subscribeMessage = new BsonDocument
                {
                    { "event", "subscribe" },
                    { "channel", "listings/add{world=36}" } // Lich only
                };

                byte[] data = subscribeMessage.ToBson();

                await ws.SendAsync(
                    new ArraySegment<byte>(data),
                    WebSocketMessageType.Binary,
                    true,
                    cts.Token
                );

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
                    );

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

                    LogMessage(message.ToJson());
                }
                else if (result.MessageType == WebSocketMessageType.Text)
                {
                    LogMessage(Encoding.UTF8.GetString(ms.ToArray()));
                }
            }
        }

        private void Parse_incomming_message(BsonDocument Message)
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
                $"[{DateTime.Now:HH:mm:ss}] Listing recieved \r\n"
            );
        }
    }
}

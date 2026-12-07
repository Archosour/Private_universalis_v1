using MongoDB.Bson.Serialization;
using MongoDB.Bson;
using System;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;

namespace Private_universalis_v1
{
    public partial class Main_Window
    {

        Dictionary<int, List<Listing>> Listings = new();
        Dictionary<int, List<Listing>> Items = new();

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
                    { "channel", "listings/add{world=36}" }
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

                    LogMessage(message.ToJson());
                }
                else if (result.MessageType == WebSocketMessageType.Text)
                {
                    LogMessage(Encoding.UTF8.GetString(ms.ToArray()));
                }
            }
        }

        private void Handle_items(Root_Listings listings)
        {
            try
            {
                Handle_lisings(listings);

                int Item_id = listings.world;

                if (Items.TryGetValue(Item_id, out List<Listing> Current_list) == false)
                    Items.Add(Item_id, listings.listings);
                else
                {
                    List<Listing> Incomming = listings.listings;

                    List<Listing> New_list = Current_list.Concat(Incomming)
                        .GroupBy(x => x.listingID)
                        .Select(g => g.First())
                        .ToList();

                    Items[Item_id] = New_list;
                }
            }
            catch { }
            finally
            {
                foreach (var Per_world in Items)
                {
                    foreach (var item in Per_world.Value)
                    {
                        if (!displayedItems.Any(x => x.item_id == item.itemID))
                        {
                            displayedItems.Add(new() { item_id = item.itemID, listings = new() { item }, Names = Translations.Data[item.itemID] });
                        }
                    }
                }
            }
        }

        private void Handle_lisings(Root_Listings listings)
        {
            try
            {
                int World = listings.world;

                if (Listings.TryGetValue(World, out List<Listing> Current_list) == false)
                    Listings.Add(World, listings.listings);
                else
                {
                    List<Listing> Incomming = listings.listings;

                    List<Listing> New_list = Current_list.Concat(Incomming)
                        .GroupBy(x => x.listingID)
                        .Select(g => g.First())
                        .ToList();

                    Listings[World] = New_list;
                }
            }
            catch { }
            finally
            {
                foreach (var Per_world in Listings)
                {
                    foreach (var item in Per_world.Value)
                    {
                        if (!displayedListings.Any(x => x.listingID == item.listingID))
                        {
                            displayedListings.Add(item);
                        }
                    }
                }
            }
        }

        private void LogMessage(string message)
        {
            try
            {
                Root_Listings listings = Newtonsoft.Json.JsonConvert.DeserializeObject<Root_Listings>(message);

                foreach (var item in listings.listings)
                {
                    item.itemID = listings.item;
                }

                Handle_lisings(listings);
                Handle_items(listings);
            }
            catch { }
            finally
            {

            }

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


using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using Private_Universalis_v2_Ingestion.Configuration;
using Private_Universalis_v2_Ingestion.Monitoring;
using Private_Universalis_v2_Ingestion.Spooling;
using Private_Universalis_v2_Ingestion.WebSocket;
using System.Collections.Concurrent;
using System.Net.WebSockets;

namespace Tests_ingestion;

public sealed class WebSocketReceiverTests
{
    [Fact]
    public async Task ConnectAsync_ShouldSendAllWorldSubscriptions()
    {
        string directory = CreateDirectory();

        try
        {
            var options = CreateOptions();
            options.SubscribeToAllWorlds = true;

            var fake = new FakeWebSocket();
            var factory = new FakeWebSocketFactory(fake);

            await using var writer = new SpoolWriter(directory, 256);

            var receiver = CreateReceiver(options, writer, factory);

            using IUniversalisWebSocket socket =
                await receiver.ConnectAsync(CancellationToken.None);

            Assert.Equal(3, fake.SentMessages.Count);

            string[] expected =
            [
                "listings/add",
                "listings/remove",
                "sales/add"
            ];

            for (int i = 0; i < expected.Length; i++)
            {
                var document = BsonSerializerHelper.Deserialize(
                    fake.SentMessages[i]);

                Assert.Equal("subscribe", document["event"].AsString);
                Assert.Equal(expected[i], document["channel"].AsString);
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task ConnectAsync_ShouldSendSelectedWorldSubscriptions()
    {
        string directory = CreateDirectory();

        try
        {
            var options = CreateOptions();
            options.SubscribeToAllWorlds = false;
            options.Worlds = [36, 42];

            var fake = new FakeWebSocket();
            var factory = new FakeWebSocketFactory(fake);

            await using var writer = new SpoolWriter(directory, 256);

            var receiver = CreateReceiver(options, writer, factory);

            using IUniversalisWebSocket socket =
                await receiver.ConnectAsync(CancellationToken.None);

            string[] expected =
            [
                "listings/add{world=36}",
                "listings/add{world=42}",
                "listings/remove{world=36}",
                "listings/remove{world=42}",
                "sales/add{world=36}",
                "sales/add{world=42}"
            ];

            Assert.Equal(expected.Length, fake.SentMessages.Count);

            for (int i = 0; i < expected.Length; i++)
            {
                var document = BsonSerializerHelper.Deserialize(
                    fake.SentMessages[i]);

                Assert.Equal(expected[i], document["channel"].AsString);
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task ReceiveAndStoreAsync_ShouldPreserveFragmentsAndConnectionMetadata()
    {
        string directory = CreateDirectory();

        try
        {
            var options = CreateOptions();

            var firstSocket = new FakeWebSocket();
            var secondSocket = new FakeWebSocket();

            var factory = new FakeWebSocketFactory(
                firstSocket, secondSocket);

            byte[] firstPayload = new BsonDocument
            {
                { "event", "listings/add" },
                { "item", 123 },
                { "world", 36 }
            }.ToBson();

            byte[] secondPayload = new BsonDocument
            {
                { "event", "sales/add" },
                { "item", 456 },
                { "world", 42 }
            }.ToBson();

            byte[] thirdPayload = new BsonDocument
            {
                { "event", "listings/remove" },
                { "item", 789 },
                { "world", 36 }
            }.ToBson();

            firstSocket.EnqueueFragment(
                firstPayload[..10], false);

            firstSocket.EnqueueFragment(
                firstPayload[10..], true);

            firstSocket.EnqueueFragment(
                secondPayload[..15], false);

            firstSocket.EnqueueFragment(
                secondPayload[15..], true);

            secondSocket.EnqueueFragment(thirdPayload, true);

            string segmentFile;

            await using (var writer = new SpoolWriter(directory, 256))
            {
                var receiver = CreateReceiver(options, writer, factory);

                using IUniversalisWebSocket firstConnection =
                    await receiver.ConnectAsync(CancellationToken.None);

                Assert.True(await receiver.ReceiveAndStoreAsync(
                    firstConnection, CancellationToken.None));

                Assert.True(await receiver.ReceiveAndStoreAsync(
                    firstConnection, CancellationToken.None));

                using IUniversalisWebSocket secondConnection =
                    await receiver.ConnectAsync(CancellationToken.None);

                Assert.True(await receiver.ReceiveAndStoreAsync(
                    secondConnection, CancellationToken.None));
            }

            segmentFile = Directory
                .GetFiles(directory, "*.segment")
                .Single();

            var reader = new SpoolReader();
            var records = new List<Private_Universalis_v2_Ingestion.Models.SpoolRecord>();

            await foreach (var record in reader.ReadFileAsync(segmentFile))
            {
                records.Add(record);
            }

            Assert.Equal(3, records.Count);

            Assert.Equal(firstPayload, records[0].Payload);
            Assert.Equal(secondPayload, records[1].Payload);
            Assert.Equal(thirdPayload, records[2].Payload);

            Assert.Equal(1UL, records[0].SequenceNumber);
            Assert.Equal(2UL, records[1].SequenceNumber);
            Assert.Equal(1UL, records[2].SequenceNumber);

            Assert.Equal(
                records[0].ConnectionId,
                records[1].ConnectionId);

            Assert.NotEqual(
                records[0].ConnectionId,
                records[2].ConnectionId);

            Assert.NotEqual(Guid.Empty, records[0].EventId);
            Assert.NotEqual(Guid.Empty, records[1].EventId);
            Assert.NotEqual(Guid.Empty, records[2].EventId);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task ReceiveAndStoreAsync_ShouldReturnFalseOnServerClose()
    {
        string directory = CreateDirectory();

        try
        {
            var options = CreateOptions();

            var fake = new FakeWebSocket();
            fake.EnqueueClose();

            var factory = new FakeWebSocketFactory(fake);

            await using var writer = new SpoolWriter(directory, 256);

            var receiver = CreateReceiver(options, writer, factory);

            using IUniversalisWebSocket socket =
                await receiver.ConnectAsync(CancellationToken.None);

            bool result = await receiver.ReceiveAndStoreAsync(
                socket, CancellationToken.None);

            Assert.False(result);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static WebSocketReceiver CreateReceiver(
        UniversalisOptions options,
        SpoolWriter writer,
        IUniversalisWebSocketFactory factory)
    {
        var metrics = new IngestionMetrics();

        return new WebSocketReceiver(
            options,
            writer,
            factory,
            metrics,
            NullLogger<WebSocketReceiver>.Instance);
    }


    private static UniversalisOptions CreateOptions()
    {
        return new UniversalisOptions
        {
            WebSocketUrl = "ws://localhost:12345/api/ws",
            SubscribeToAllWorlds = true,
            Channels =
            [
                "listings/add",
                "listings/remove",
                "sales/add"
            ]
        };
    }

    private static string CreateDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(directory);

        return directory;
    }

    private static class BsonSerializerHelper
    {
        public static BsonDocument Deserialize(byte[] bytes)
        {
            return MongoDB.Bson.Serialization.BsonSerializer
                .Deserialize<BsonDocument>(bytes);
        }
    }

    private sealed class FakeWebSocketFactory(
        params FakeWebSocket[] sockets)
        : IUniversalisWebSocketFactory
    {
        private readonly Queue<FakeWebSocket> _sockets =
            new(sockets);

        public IUniversalisWebSocket Create()
        {
            if (_sockets.Count == 0)
                throw new InvalidOperationException(
                    "No fake WebSocket instances remain.");

            return _sockets.Dequeue();
        }
    }

    private sealed class FakeWebSocket : IUniversalisWebSocket
    {
        private readonly ConcurrentQueue<ReceivedFrame> _frames = new();

        public List<byte[]> SentMessages { get; } = [];

        public WebSocketState State { get; private set; }
            = WebSocketState.None;

        public WebSocketCloseStatus? CloseStatus { get; private set; }

        public Task ConnectAsync(
            Uri uri,
            CancellationToken cancellationToken)
        {
            State = WebSocketState.Open;
            return Task.CompletedTask;
        }

        public Task SendAsync(
            ArraySegment<byte> buffer,
            WebSocketMessageType messageType,
            bool endOfMessage,
            CancellationToken cancellationToken)
        {
            SentMessages.Add(buffer.ToArray());
            return Task.CompletedTask;
        }

        public void EnqueueFragment(byte[] data, bool endOfMessage)
        {
            _frames.Enqueue(new ReceivedFrame(
                data,
                WebSocketMessageType.Binary,
                endOfMessage,
                null));
        }

        public void EnqueueClose()
        {
            _frames.Enqueue(new ReceivedFrame(
                [],
                WebSocketMessageType.Close,
                true,
                WebSocketCloseStatus.NormalClosure));
        }

        public Task<WebSocketReceiveResult> ReceiveAsync(
            ArraySegment<byte> buffer,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!_frames.TryDequeue(out ReceivedFrame? frame))
            {
                throw new InvalidOperationException(
                    "No simulated WebSocket frame is available.");
            }

            if (frame.Data.Length > buffer.Count)
            {
                throw new InvalidOperationException(
                    "Simulated frame exceeds the receive buffer.");
            }

            frame.Data.CopyTo(buffer.Array!, buffer.Offset);

            if (frame.MessageType == WebSocketMessageType.Close)
            {
                CloseStatus = frame.CloseStatus;
            }

            var result = new WebSocketReceiveResult(
                frame.Data.Length,
                frame.MessageType,
                frame.EndOfMessage,
                frame.CloseStatus,
                frame.CloseStatus?.ToString());

            return Task.FromResult(result);
        }

        public void Dispose()
        {
            State = WebSocketState.Closed;
        }

        private sealed record ReceivedFrame(
            byte[] Data,
            WebSocketMessageType MessageType,
            bool EndOfMessage,
            WebSocketCloseStatus? CloseStatus);
    }
}

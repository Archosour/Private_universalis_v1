using MongoDB.Bson;
using Private_Universalis_v2_Ingestion.Configuration;
using Private_Universalis_v2_Ingestion.Models;
using Private_Universalis_v2_Ingestion.Spooling;

namespace Private_Universalis_v2_Ingestion.WebSocket
{

    using System.Net.WebSockets;
    using MongoDB.Bson;

    public sealed class WebSocketReceiver
    {
        private const int BufferSize = 64 * 1024;
        private const int MaximumMessageSize = 16 * 1024 * 1024;

        private readonly UniversalisOptions _options;
        private readonly SpoolWriter _spoolWriter;
        private readonly IUniversalisWebSocketFactory _socketFactory;
        private readonly ILogger<WebSocketReceiver> _logger;

        private Guid _connectionId;
        private ulong _sequenceNumber;

        public WebSocketReceiver(
            UniversalisOptions options,
            SpoolWriter spoolWriter,
            IUniversalisWebSocketFactory socketFactory,
            ILogger<WebSocketReceiver> logger)
        {
            _options = options;
            _spoolWriter = spoolWriter;
            _socketFactory = socketFactory;
            _logger = logger;
        }

        public async Task<IUniversalisWebSocket> ConnectAsync(
            CancellationToken cancellationToken)
        {
            IUniversalisWebSocket socket = _socketFactory.Create();

            _connectionId = Guid.NewGuid();
            _sequenceNumber = 0;

            try
            {
                _logger.LogInformation(
                    "Connecting to Universalis at {Url}. Connection ID: {ConnectionId}",
                    _options.WebSocketUrl,
                    _connectionId);

                await socket.ConnectAsync(
                    new Uri(_options.WebSocketUrl),
                    cancellationToken);

                await SubscribeAsync(socket, cancellationToken);

                return socket;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        private async Task SubscribeAsync(
            IUniversalisWebSocket socket,
            CancellationToken cancellationToken)
        {
            foreach (string channel in GetChannels())
            {
                var message = new BsonDocument
            {
                { "event", "subscribe" },
                { "channel", channel }
            };

                await socket.SendAsync(
                    new ArraySegment<byte>(message.ToBson()),
                    WebSocketMessageType.Binary,
                    true,
                    cancellationToken);

                _logger.LogInformation(
                    "Subscribed to Universalis channel {Channel}",
                    channel);
            }
        }

        private IEnumerable<string> GetChannels()
        {
            foreach (string channel in _options.Channels)
            {
                if (_options.SubscribeToAllWorlds)
                {
                    yield return channel;
                    continue;
                }

                foreach (int world in _options.Worlds)
                {
                    yield return $"{channel}{{world={world}}}";
                }
            }
        }

        public async Task<byte[]?> ReceiveMessageAsync(
            IUniversalisWebSocket socket,
            CancellationToken cancellationToken)
        {
            byte[] buffer = new byte[BufferSize];

            using var messageStream = new MemoryStream();

            while (true)
            {
                WebSocketReceiveResult result = await socket.ReceiveAsync(
                    new ArraySegment<byte>(buffer),
                    cancellationToken);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    _logger.LogWarning(
                        "Universalis closed the connection. Status: {Status}",
                        socket.CloseStatus);

                    return null;
                }

                if (result.MessageType != WebSocketMessageType.Binary)
                {
                    throw new InvalidDataException(
                        $"Expected binary BSON, received {result.MessageType}.");
                }

                if (messageStream.Length + result.Count > MaximumMessageSize)
                {
                    throw new InvalidDataException(
                        "WebSocket message exceeds the maximum permitted size.");
                }

                await messageStream.WriteAsync(
                    buffer.AsMemory(0, result.Count),
                    cancellationToken);

                if (result.EndOfMessage)
                    return messageStream.ToArray();
            }
        }

        public async Task<bool> ReceiveAndStoreAsync(
            IUniversalisWebSocket socket,
            CancellationToken cancellationToken)
        {
            byte[]? payload = await ReceiveMessageAsync(
                socket, cancellationToken);

            if (payload == null)
                return false;

            ulong sequence = checked(++_sequenceNumber);

            var record = new SpoolRecord
            {
                EventId = Guid.NewGuid(),
                ConnectionId = _connectionId,
                SequenceNumber = sequence,
                ReceivedAtUtc = DateTime.UtcNow,
                Payload = payload
            };

            await _spoolWriter.AppendAsync(record, cancellationToken);

            _logger.LogDebug(
                "Stored message {SequenceNumber}, {PayloadLength} bytes",
                sequence,
                payload.Length);

            return true;
        }

        public async Task RunConnectionAsync(
            CancellationToken cancellationToken)
        {
            using IUniversalisWebSocket socket =
                await ConnectAsync(cancellationToken);

            _logger.LogInformation("Starting message reception.");

            while (!cancellationToken.IsCancellationRequested)
            {
                bool received = await ReceiveAndStoreAsync(
                    socket, cancellationToken);

                if (!received)
                    break;
            }
        }
    }

}

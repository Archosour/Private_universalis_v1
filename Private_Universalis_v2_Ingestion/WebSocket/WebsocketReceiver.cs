using MongoDB.Bson;
using Private_Universalis_v2_Ingestion.Configuration;
using System.Net.WebSockets;
using Private_Universalis_v2_Ingestion.Models;
using Private_Universalis_v2_Ingestion.Spooling;

namespace Private_Universalis_v2_Ingestion.WebSocket
{
    public sealed class WebSocketReceiver
    {
        private readonly UniversalisOptions _options;
        private readonly ILogger<WebSocketReceiver> _logger;

        private readonly SpoolWriter _spoolWriter;

        private Guid _connectionId;
        private ulong _sequenceNumber;

        public WebSocketReceiver(
    UniversalisOptions options,
    SpoolWriter spoolWriter,
    ILogger<WebSocketReceiver> logger)
        {
            _options = options;
            _spoolWriter = spoolWriter;
            _logger = logger;
        }

        public async Task<ClientWebSocket> ConnectAsync(CancellationToken cancellationToken)
        {
            var socket = new ClientWebSocket();

            _connectionId = Guid.NewGuid();
            _sequenceNumber = 0;

            _logger.LogInformation(
                "Starting new Universalis connection {ConnectionId}",
                _connectionId);

            try
            {
                _logger.LogInformation("Connecting to Universalis at {Url}", _options.WebSocketUrl);

                await socket.ConnectAsync(
                    new Uri(_options.WebSocketUrl),
                    cancellationToken);

                _logger.LogInformation(
                    "Connected to Universalis. WebSocket state: {State}",
                    socket.State);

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
            ClientWebSocket socket,
            CancellationToken cancellationToken)
        {
            foreach (string channel in GetChannels())
            {
                var message = new BsonDocument
            {
                { "event", "subscribe" },
                { "channel", channel }
            };

                byte[] payload = message.ToBson();

                await socket.SendAsync(
                    new ArraySegment<byte>(payload),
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
            ClientWebSocket socket,
            CancellationToken cancellationToken)
        {
            const int BufferSize = 64 * 1024;
            const int MaximumMessageSize = 16 * 1024 * 1024;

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
                        "Universalis closed the WebSocket connection. Status: {Status}",
                        result.CloseStatus);

                    return null;
                }

                if (result.MessageType != WebSocketMessageType.Binary)
                {
                    throw new InvalidDataException(
                        $"Expected a binary BSON message, received {result.MessageType}.");
                }

                if (messageStream.Length + result.Count > MaximumMessageSize)
                {
                    throw new InvalidDataException(
                        $"WebSocket message exceeds the {MaximumMessageSize} byte limit.");
                }

                await messageStream.WriteAsync(
                    buffer.AsMemory(0, result.Count),
                    cancellationToken);

                if (result.EndOfMessage)
                {
                    return messageStream.ToArray();
                }
            }
        }

        public async Task<bool> ReceiveAndStoreAsync(
    ClientWebSocket socket,
    CancellationToken cancellationToken)
        {
            byte[]? payload = await ReceiveMessageAsync(
                socket,
                cancellationToken);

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

            await _spoolWriter.AppendAsync(
                record,
                cancellationToken);

            _logger.LogDebug(
                "Stored WebSocket message {SequenceNumber}, {PayloadLength} bytes",
                sequence,
                payload.Length);

            return true;
        }


        public async Task RunConnectionAsync(
            CancellationToken cancellationToken)
        {
            using ClientWebSocket socket = await ConnectAsync(
                cancellationToken);

            _logger.LogInformation(
                "Starting Universalis message reception.");

            while (!cancellationToken.IsCancellationRequested)
            {
                bool received = await ReceiveAndStoreAsync(
                    socket,
                    cancellationToken);

                if (!received)
                {
                    _logger.LogWarning(
                        "Universalis connection closed by remote server.");

                    break;
                }
            }
        }

    }

}

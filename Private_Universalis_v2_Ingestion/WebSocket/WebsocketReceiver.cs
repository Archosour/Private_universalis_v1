using Private_Universalis_v2_Ingestion.Configuration;
using Private_Universalis_v2_Ingestion.Models;
using Private_Universalis_v2_Ingestion.Monitoring;
using Private_Universalis_v2_Ingestion.Spooling;
using System.Net.WebSockets;
using MongoDB.Bson;
using System.Collections.Concurrent;
using System.Diagnostics;

namespace Private_Universalis_v2_Ingestion.WebSocket;

public sealed class WebSocketReceiver
{
    private const int BufferSize = 64 * 1024;
    private const int MaximumMessageSize = 16 * 1024 * 1024;

    private readonly UniversalisOptions _options;
    private readonly SpoolWriter _spoolWriter;
    private readonly IUniversalisWebSocketFactory _socketFactory;
    private readonly IngestionMetrics _metrics;
    private readonly ILogger<WebSocketReceiver> _logger;

    private readonly ConcurrentDictionary<IUniversalisWebSocket, ConnectionState>
        _connections = new(ReferenceEqualityComparer.Instance);

    public WebSocketReceiver(
        UniversalisOptions options,
        SpoolWriter spoolWriter,
        IUniversalisWebSocketFactory socketFactory,
        IngestionMetrics metrics,
        ILogger<WebSocketReceiver> logger)
    {
        _options = options;
        _spoolWriter = spoolWriter;
        _socketFactory = socketFactory;
        _metrics = metrics;
        _logger = logger;
    }

    public async Task<IUniversalisWebSocket> ConnectAsync(
        CancellationToken cancellationToken)
    {
        IUniversalisWebSocket socket = _socketFactory.Create();
        Guid connectionId = Guid.NewGuid();

        try
        {
            _logger.LogInformation(
                "Connecting to Universalis at {Url}. Connection ID: {ConnectionId}",
                _options.WebSocketUrl,
                connectionId);

            await socket.ConnectAsync(
                new Uri(_options.WebSocketUrl),
                cancellationToken);

            await SubscribeAsync(socket, cancellationToken);

            var state = new ConnectionState(connectionId);

            if (!_connections.TryAdd(socket, state))
            {
                throw new InvalidOperationException(
                    "Could not register the new WebSocket connection.");
            }

            _metrics.SetConnection(connectionId);

            _logger.LogInformation(
                "Universalis connection established. Connection ID: {ConnectionId}. Subscriptions: {SubscriptionCount}.",
                connectionId,
                GetChannels().Count());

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
        var channels = new HashSet<string>(
            StringComparer.Ordinal);

        foreach (string channel in _options.Channels)
        {
            if (_options.SubscribeToAllWorlds)
            {
                if (channels.Add(channel))
                    yield return channel;

                continue;
            }

            foreach (int world in _options.Worlds)
            {
                string subscription = $"{channel}{{world={world}}}";

                if (channels.Add(subscription))
                    yield return subscription;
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
                _connections.TryGetValue(
                    socket,
                    out ConnectionState? state);

                _logger.LogWarning(
                    "Universalis closed the WebSocket connection. " +
                    "Connection ID: {ConnectionId}. " +
                    "Close status: {CloseStatus}.",
                    state?.ConnectionId,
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
        if (!_connections.TryGetValue(socket, out ConnectionState? state))
        {
            throw new InvalidOperationException(
                "The WebSocket connection has not been registered.");
        }

        byte[]? payload = await ReceiveMessageAsync(
            socket,
            cancellationToken);

        if (payload == null)
            return false;

        ulong nextSequence = checked(state.SequenceNumber + 1);

        var record = new SpoolRecord
        {
            EventId = Guid.NewGuid(),
            ConnectionId = state.ConnectionId,
            SequenceNumber = nextSequence,
            ReceivedAtUtc = DateTime.UtcNow,
            Payload = payload
        };

        // Counters and sequence are only updated after a successful append.
        await _spoolWriter.AppendAsync(record, cancellationToken);

        state.SequenceNumber = nextSequence;

        _metrics.RecordPersisted(payload.Length);

        _logger.LogDebug(
            "Stored message {SequenceNumber} for connection {ConnectionId}, {PayloadLength} bytes",
            nextSequence,
            state.ConnectionId,
            payload.Length);

        return true;
    }

    public async Task RunConnectionAsync(
        CancellationToken cancellationToken)
    {
        IUniversalisWebSocket socket = await ConnectAsync(cancellationToken);

        try
        {
            _connections.TryGetValue(
                socket,
                out ConnectionState? state);

            _logger.LogInformation(
                "Starting message reception. Connection ID: {ConnectionId}.",
                state?.ConnectionId);

            while (!cancellationToken.IsCancellationRequested)
            {
                bool received = await ReceiveAndStoreAsync(
                    socket,
                    cancellationToken);

                if (!received)
                    break;
            }
        }
        finally
        {
            if (_connections.TryRemove(
                socket,
                out ConnectionState? state))
            {
                TimeSpan connectionDuration =
                    Stopwatch.GetElapsedTime(state.StartedTimestamp);

                _metrics.ClearConnection(state.ConnectionId);

                if (cancellationToken.IsCancellationRequested)
                {
                    _logger.LogInformation(
                        "WebSocket connection stopped due to application shutdown. " +
                        "Connection ID: {ConnectionId}. Lifetime: {Duration}. " +
                        "Messages persisted: {SequenceNumber}.",
                        state.ConnectionId,
                        connectionDuration,
                        state.SequenceNumber);
                }
                else
                {
                    _logger.LogWarning(
                        "WebSocket connection ended. " +
                        "Connection ID: {ConnectionId}. Lifetime: {Duration}. " +
                        "Messages persisted: {SequenceNumber}.",
                        state.ConnectionId,
                        connectionDuration,
                        state.SequenceNumber);
                }
            }

            socket.Dispose();

            _logger.LogInformation(
                "Universalis WebSocket connection closed and disposed.");
        }
    }

    private sealed class ConnectionState
    {
        public Guid ConnectionId { get; }

        public ulong SequenceNumber { get; set; }

        public long StartedTimestamp { get; }

        public ConnectionState(Guid connectionId)
        {
            ConnectionId = connectionId;
            SequenceNumber = 0;
            StartedTimestamp = Stopwatch.GetTimestamp();
        }
    }
}
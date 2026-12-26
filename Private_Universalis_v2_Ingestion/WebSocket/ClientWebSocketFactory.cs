using System.Net.WebSockets;

namespace Private_Universalis_v2_Ingestion.WebSocket
{
    public sealed class ClientWebSocketFactory : IUniversalisWebSocketFactory
    {
        public IUniversalisWebSocket Create()
        {
            return new ClientWebSocketAdapter();
        }
    }

    public sealed class ClientWebSocketAdapter : IUniversalisWebSocket
    {
        private readonly ClientWebSocket _socket = new();

        public WebSocketState State => _socket.State;

        public WebSocketCloseStatus? CloseStatus => _socket.CloseStatus;

        public Task ConnectAsync(
            Uri uri,
            CancellationToken cancellationToken)
        {
            return _socket.ConnectAsync(uri, cancellationToken);
        }

        public Task SendAsync(
            ArraySegment<byte> buffer,
            WebSocketMessageType messageType,
            bool endOfMessage,
            CancellationToken cancellationToken)
        {
            return _socket.SendAsync(
                buffer, messageType, endOfMessage, cancellationToken);
        }

        public Task<WebSocketReceiveResult> ReceiveAsync(
            ArraySegment<byte> buffer,
            CancellationToken cancellationToken)
        {
            return _socket.ReceiveAsync(buffer, cancellationToken);
        }

        public void Dispose()
        {
            _socket.Dispose();
        }
    }
}

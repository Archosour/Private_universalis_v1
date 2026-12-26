using System.Net.WebSockets;

namespace Private_Universalis_v2_Ingestion.WebSocket
{
    public interface IUniversalisWebSocket : IDisposable
    {
        Task ConnectAsync(Uri uri, CancellationToken cancellationToken);

        Task SendAsync(
            ArraySegment<byte> buffer,
            WebSocketMessageType messageType,
            bool endOfMessage,
            CancellationToken cancellationToken);

        Task<WebSocketReceiveResult> ReceiveAsync(
            ArraySegment<byte> buffer,
            CancellationToken cancellationToken);

        WebSocketState State { get; }

        WebSocketCloseStatus? CloseStatus { get; }
    }

    public interface IUniversalisWebSocketFactory
    {
        IUniversalisWebSocket Create();
    }

}

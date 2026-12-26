namespace Private_Universalis_v2_Contracts.Events
{
    public sealed class RawEvent
    {
        public Guid EventId { get; init; }

        public Guid ConnectionId { get; init; }

        public ulong SequenceNumber { get; init; }

        public DateTime ReceivedAtUtc { get; init; }

        public uint PayloadSize { get; init; }

        public byte[] Payload { get; init; } = [];
    }
}

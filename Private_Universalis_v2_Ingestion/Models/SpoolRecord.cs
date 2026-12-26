using System;
using System.Collections.Generic;
using System.Text;

namespace Private_Universalis_v2_Ingestion.Models
{
    public sealed class SpoolRecord
    {
        public Guid EventId { get; init; }

        public Guid ConnectionId { get; init; }

        public ulong SequenceNumber { get; init; }

        public DateTime ReceivedAtUtc { get; init; }

        public byte[] Payload { get; init; } = [];

        public int PayloadLength => Payload.Length;
    }
}

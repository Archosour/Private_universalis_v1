using Private_Universalis_v2_Ingestion.Models;
using System.Buffers.Binary;

namespace Private_Universalis_v2_Ingestion.Spooling
{
    public sealed class SpoolReader
    {
        private static readonly byte[] Magic = "USPL"u8.ToArray();

        private const ushort FormatVersion = 2;
        private const int FixedHeaderSize = 62;
        private const int MaximumPayloadSize = 16 * 1024 * 1024;

        public async IAsyncEnumerable<SpoolRecord> ReadFileAsync(
            string filePath,
            bool allowIncompleteTail = false,
            [System.Runtime.CompilerServices.EnumeratorCancellation]
        CancellationToken cancellationToken = default)
        {
            if (!File.Exists(filePath))
                throw new FileNotFoundException(
                    "Spool file was not found.", filePath);

            await using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 64 * 1024,
                options: FileOptions.Asynchronous |
                         FileOptions.SequentialScan);

            byte[] header = new byte[FixedHeaderSize];

            while (stream.Position < stream.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();

                long recordStart = stream.Position;

                int headerBytes = await ReadAtMostAsync(
                    stream, header, cancellationToken);

                if (headerBytes == 0)
                    yield break;

                if (headerBytes < FixedHeaderSize)
                {
                    if (allowIncompleteTail)
                        yield break;

                    throw new InvalidDataException(
                        $"Incomplete record header at offset {recordStart}.");
                }

                if (!header.AsSpan(0, 4).SequenceEqual(Magic))
                    throw new InvalidDataException(
                        $"Invalid record identifier at offset {recordStart}.");

                ushort version =
                    BinaryPrimitives.ReadUInt16LittleEndian(
                        header.AsSpan(4, 2));

                if (version != FormatVersion)
                    throw new InvalidDataException(
                        $"Unsupported spool version: {version}.");

                Guid eventId = new(header.AsSpan(6, 16));
                Guid connectionId = new(header.AsSpan(22, 16));

                ulong sequenceNumber =
                    BinaryPrimitives.ReadUInt64LittleEndian(
                        header.AsSpan(38, 8));

                long ticks =
                    BinaryPrimitives.ReadInt64LittleEndian(
                        header.AsSpan(46, 8));

                int payloadLength =
                    BinaryPrimitives.ReadInt32LittleEndian(
                        header.AsSpan(54, 4));

                uint expectedChecksum =
                    BinaryPrimitives.ReadUInt32LittleEndian(
                        header.AsSpan(58, 4));

                if (eventId == Guid.Empty ||
                    connectionId == Guid.Empty)
                    throw new InvalidDataException(
                        $"Invalid record IDs at offset {recordStart}.");

                if (ticks < DateTime.MinValue.Ticks ||
                    ticks > DateTime.MaxValue.Ticks)
                    throw new InvalidDataException(
                        $"Invalid timestamp at offset {recordStart}.");

                if (payloadLength < 0 ||
                    payloadLength > MaximumPayloadSize)
                    throw new InvalidDataException(
                        $"Invalid payload length at offset {recordStart}.");

                byte[] payload = new byte[payloadLength];

                int payloadBytes = await ReadAtMostAsync(
                    stream, payload, cancellationToken);

                if (payloadBytes < payloadLength)
                {
                    if (allowIncompleteTail)
                        yield break;

                    throw new InvalidDataException(
                        $"Incomplete payload at offset {recordStart}.");
                }

                uint actualChecksum = SpoolChecksum.Calculate(payload);

                if (actualChecksum != expectedChecksum)
                    throw new InvalidDataException(
                        $"Checksum mismatch at offset {recordStart}.");

                yield return new SpoolRecord
                {
                    EventId = eventId,
                    ConnectionId = connectionId,
                    SequenceNumber = sequenceNumber,
                    ReceivedAtUtc = new DateTime(
                        ticks, DateTimeKind.Utc),
                    Payload = payload
                };
            }
        }

        private static async Task<int> ReadAtMostAsync(
            Stream stream,
            byte[] buffer,
            CancellationToken cancellationToken)
        {
            int totalRead = 0;

            while (totalRead < buffer.Length)
            {
                int bytesRead = await stream.ReadAsync(
                    buffer.AsMemory(totalRead), cancellationToken);

                if (bytesRead == 0)
                    break;

                totalRead += bytesRead;
            }

            return totalRead;
        }
    }
}

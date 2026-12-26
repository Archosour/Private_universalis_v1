using System.Buffers.Binary;

namespace Private_Universalis_v2_Ingestion.Spooling
{
    public sealed record SpoolRecoveryResult(
        string FilePath,
        long RecordsRecovered,
        long OriginalLength,
        long RecoveredLength,
        bool IncompleteTailRemoved)
    {
        public long BytesRemoved => OriginalLength - RecoveredLength;
    }

    public sealed class SpoolRecovery
    {
        private static readonly byte[] Magic = "USPL"u8.ToArray();

        private const ushort FormatVersion = 2;
        private const int FixedHeaderSize = 62;
        private const int MaximumPayloadSize = 16 * 1024 * 1024;

        public async Task<IReadOnlyList<SpoolRecoveryResult>> RecoverDirectoryAsync(
            string directory,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directory);

            string fullPath = Path.GetFullPath(directory);

            if (!Directory.Exists(fullPath))
                return [];

            var results = new List<SpoolRecoveryResult>();

            foreach (string file in Directory.GetFiles(fullPath, "*.open"))
            {
                cancellationToken.ThrowIfCancellationRequested();

                results.Add(await RecoverFileAsync(file, cancellationToken));
            }

            return results;
        }

        private async Task<SpoolRecoveryResult> RecoverFileAsync(
            string filePath,
            CancellationToken cancellationToken)
        {
            string fullPath = Path.GetFullPath(filePath);

            await using var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.ReadWrite,
                FileShare.None,
                bufferSize: 64 * 1024,
                options: FileOptions.Asynchronous);

            long originalLength = stream.Length;
            long validLength = 0;
            long recordsRecovered = 0;
            bool incompleteTailRemoved = false;

            byte[] header = new byte[FixedHeaderSize];

            while (validLength < originalLength)
            {
                cancellationToken.ThrowIfCancellationRequested();

                stream.Position = validLength;

                int headerBytes = await ReadAtMostAsync(
                    stream, header, cancellationToken);

                if (headerBytes < FixedHeaderSize)
                {
                    incompleteTailRemoved = true;
                    break;
                }

                ValidateHeader(header, validLength);

                int payloadLength = BinaryPrimitives.ReadInt32LittleEndian(
                    header.AsSpan(54, 4));

                uint expectedChecksum =
                    BinaryPrimitives.ReadUInt32LittleEndian(
                        header.AsSpan(58, 4));

                if (payloadLength < 0 || payloadLength > MaximumPayloadSize)
                {
                    throw new InvalidDataException(
                        $"Invalid payload length at offset {validLength}.");
                }

                long recordLength = FixedHeaderSize + (long)payloadLength;

                if (originalLength - validLength < recordLength)
                {
                    incompleteTailRemoved = true;
                    break;
                }

                byte[] payload = new byte[payloadLength];

                int payloadBytes = await ReadAtMostAsync(
                    stream, payload, cancellationToken);

                if (payloadBytes != payloadLength)
                {
                    incompleteTailRemoved = true;
                    break;
                }

                uint actualChecksum = SpoolChecksum.Calculate(payload);

                if (actualChecksum != expectedChecksum)
                {
                    throw new InvalidDataException(
                        $"Checksum mismatch at offset {validLength}.");
                }

                validLength += recordLength;
                recordsRecovered++;
            }

            if (incompleteTailRemoved)
            {
                stream.SetLength(validLength);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            await stream.DisposeAsync();

            string completedPath = Path.ChangeExtension(fullPath, ".segment");

            File.Move(fullPath, completedPath);

            return new SpoolRecoveryResult(
                completedPath,
                recordsRecovered,
                originalLength,
                validLength,
                incompleteTailRemoved);
        }

        private static void ValidateHeader(byte[] header, long offset)
        {
            if (!header.AsSpan(0, 4).SequenceEqual(Magic))
            {
                throw new InvalidDataException(
                    $"Invalid spool magic at offset {offset}.");
            }

            ushort version =
                BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(4, 2));

            if (version != FormatVersion)
            {
                throw new InvalidDataException(
                    $"Unsupported spool version {version} at offset {offset}.");
            }
        }

        private static async Task<int> ReadAtMostAsync(
            Stream stream,
            Memory<byte> buffer,
            CancellationToken cancellationToken)
        {
            int totalRead = 0;

            while (totalRead < buffer.Length)
            {
                int read = await stream.ReadAsync(
                    buffer[totalRead..], cancellationToken);

                if (read == 0)
                    break;

                totalRead += read;
            }

            return totalRead;
        }
    }

}

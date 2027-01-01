using System.Buffers.Binary;
using System.Diagnostics;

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

        private readonly ILogger<SpoolRecovery> _logger;

        public SpoolRecovery(ILogger<SpoolRecovery> logger)
        {
            _logger = logger;
        }

        public async Task<IReadOnlyList<SpoolRecoveryResult>> RecoverDirectoryAsync(
            string directory,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directory);

            string fullPath = Path.GetFullPath(directory);

            if (!Directory.Exists(fullPath))
            {
                _logger.LogInformation(
                    "Spool recovery directory does not exist. Nothing to recover. Directory: {Directory}",
                    fullPath);

                return [];
            }

            string[] files = Directory.GetFiles(
                fullPath,
                "*.open",
                SearchOption.TopDirectoryOnly);

            _logger.LogInformation(
                "Spool recovery started. Directory: {Directory}. Open files found: {FileCount}.",
                fullPath,
                files.Length);

            var results = new List<SpoolRecoveryResult>();

            var recoveryStopwatch = Stopwatch.StartNew();

            foreach (string file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    SpoolRecoveryResult result =
                        await RecoverFileAsync(
                            file,
                            cancellationToken);

                    results.Add(result);

                    _logger.LogInformation(
                        "Spool recovery completed for {File}. " +
                        "Records recovered: {RecordCount}, " +
                        "original size: {OriginalMB:N2} MB, " +
                        "recovered size: {RecoveredMB:N2} MB, " +
                        "bytes removed: {BytesRemoved}, " +
                        "incomplete tail removed: {IncompleteTailRemoved}.",
                        Path.GetFileName(result.FilePath),
                        result.RecordsRecovered,
                        result.OriginalLength / 1024d / 1024d,
                        result.RecoveredLength / 1024d / 1024d,
                        result.BytesRemoved,
                        result.IncompleteTailRemoved);
                }
                catch (Exception exception)
                {
                    _logger.LogError(
                        exception,
                        "Spool recovery failed for {File}. " +
                        "The original .open file has been retained for investigation.",
                        Path.GetFileName(file));

                    throw;
                }
            }

            recoveryStopwatch.Stop();

            long totalRecords = results.Sum(
                result => result.RecordsRecovered);

            long totalBytesRemoved = results.Sum(
                result => result.BytesRemoved);

            int incompleteFiles = results.Count(
                result => result.IncompleteTailRemoved);

            _logger.LogInformation(
                "Spool recovery finished. " +
                "Files recovered: {FileCount}, records recovered: {RecordCount}, " +
                "incomplete tails removed: {IncompleteFiles}, " +
                "total bytes removed: {BytesRemoved}, duration: {Duration}.",
                results.Count,
                totalRecords,
                incompleteFiles,
                totalBytesRemoved,
                recoveryStopwatch.Elapsed);

            return results;
        }

        private async Task<SpoolRecoveryResult> RecoverFileAsync(
            string filePath,
            CancellationToken cancellationToken)
        {
            string fullPath = Path.GetFullPath(filePath);

            var stopwatch = Stopwatch.StartNew();

            _logger.LogInformation(
                "Recovering spool file {File}.",
                Path.GetFileName(fullPath));

            long originalLength;
            long validLength = 0;
            long recordsRecovered = 0;
            bool incompleteTailRemoved = false;

            string completedPath = Path.ChangeExtension(
                fullPath,
                ".segment");

            await using (var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.ReadWrite,
                FileShare.None,
                bufferSize: 64 * 1024,
                options: FileOptions.Asynchronous))
            {
                originalLength = stream.Length;

                byte[] header = new byte[FixedHeaderSize];

                while (validLength < originalLength)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    stream.Position = validLength;

                    int headerBytes = await ReadAtMostAsync(
                        stream,
                        header,
                        cancellationToken);

                    if (headerBytes < FixedHeaderSize)
                    {
                        incompleteTailRemoved = true;
                        break;
                    }

                    ValidateHeader(header, validLength);

                    int payloadLength =
                        BinaryPrimitives.ReadInt32LittleEndian(
                            header.AsSpan(54, 4));

                    uint expectedChecksum =
                        BinaryPrimitives.ReadUInt32LittleEndian(
                            header.AsSpan(58, 4));

                    if (payloadLength < 0 ||
                        payloadLength > MaximumPayloadSize)
                    {
                        throw new InvalidDataException(
                            $"Invalid payload length at offset {validLength}.");
                    }

                    long recordLength =
                        FixedHeaderSize + (long)payloadLength;

                    if (originalLength - validLength < recordLength)
                    {
                        incompleteTailRemoved = true;
                        break;
                    }

                    byte[] payload = new byte[payloadLength];

                    int payloadBytes = await ReadAtMostAsync(
                        stream,
                        payload,
                        cancellationToken);

                    if (payloadBytes != payloadLength)
                    {
                        incompleteTailRemoved = true;
                        break;
                    }

                    uint actualChecksum =
                        SpoolChecksum.Calculate(payload);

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
                    long bytesRemoved = originalLength - validLength;

                    _logger.LogWarning(
                        "Incomplete spool tail detected in {File}. " +
                        "Valid records: {RecordCount}, " +
                        "truncating {BytesRemoved} bytes.",
                        Path.GetFileName(fullPath),
                        recordsRecovered,
                        bytesRemoved);

                    stream.SetLength(validLength);

                    await stream.FlushAsync(cancellationToken);

                    stream.Flush(flushToDisk: true);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (File.Exists(completedPath))
            {
                throw new IOException(
                    $"Recovery destination already exists: {completedPath}");
            }

            File.Move(
                fullPath,
                completedPath);

            stopwatch.Stop();

            return new SpoolRecoveryResult(
                completedPath,
                recordsRecovered,
                originalLength,
                validLength,
                incompleteTailRemoved);
        }

        private static void ValidateHeader(
            byte[] header,
            long offset)
        {
            if (!header.AsSpan(0, 4).SequenceEqual(Magic))
            {
                throw new InvalidDataException(
                    $"Invalid spool magic at offset {offset}.");
            }

            ushort version =
                BinaryPrimitives.ReadUInt16LittleEndian(
                    header.AsSpan(4, 2));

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
                    buffer[totalRead..],
                    cancellationToken);

                if (read == 0)
                    break;

                totalRead += read;
            }

            return totalRead;
        }
    }
}

using Private_Universalis_v2_Ingestion.Models;
using System.Buffers.Binary;

namespace Private_Universalis_v2_Ingestion.Spooling;

public sealed class SpoolWriter : IAsyncDisposable
{
    private static readonly byte[] Magic = "USPL"u8.ToArray();

    private const ushort FormatVersion = 2;
    private const int FixedHeaderSize = 62;
    private const int MaximumPayloadSize = 16 * 1024 * 1024;

    private static readonly TimeSpan MaximumSegmentAge =
        TimeSpan.FromSeconds(10);

    private readonly string _spoolDirectory;
    private readonly long _maxSegmentSizeBytes;

    private readonly SemaphoreSlim _lock = new(1, 1);

    private readonly CancellationTokenSource _rotationCts = new();
    private readonly Task _rotationTask;

    private FileStream? _currentStream;
    private string? _currentFilePath;

    private DateTime _segmentOpenedAtUtc;

    private bool _completed;
    private bool _disposed;

    public SpoolWriter(
        string spoolDirectory,
        int maxSegmentSizeMB)
    {
        if (string.IsNullOrWhiteSpace(spoolDirectory))
        {
            throw new ArgumentException(
                "Spool directory is required.",
                nameof(spoolDirectory));
        }

        if (maxSegmentSizeMB <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxSegmentSizeMB));
        }

        _spoolDirectory = Path.GetFullPath(spoolDirectory);

        _maxSegmentSizeBytes =
            (long)maxSegmentSizeMB * 1024 * 1024;

        Directory.CreateDirectory(_spoolDirectory);

        _rotationTask = RunRotationLoopAsync(
            _rotationCts.Token);
    }

    public async Task AppendAsync(
        SpoolRecord record,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (record.Payload.Length > MaximumPayloadSize)
        {
            throw new InvalidDataException(
                "WebSocket message exceeds the maximum payload size.");
        }

        if (record.EventId == Guid.Empty)
        {
            throw new ArgumentException(
                "Event ID is required.");
        }

        if (record.ConnectionId == Guid.Empty)
        {
            throw new ArgumentException(
                "Connection ID is required.");
        }

        byte[] serializedRecord = Serialize(record);

        await _lock.WaitAsync(cancellationToken);

        try
        {
            ObjectDisposedException.ThrowIf(
                _disposed || _completed,
                this);

            if (_currentStream == null ||
                _currentStream.Length + serializedRecord.Length >
                _maxSegmentSizeBytes)
            {
                await CloseCurrentSegmentAsync();

                OpenNewSegment();
            }

            await _currentStream!.WriteAsync(
                serializedRecord,
                cancellationToken);

            // Ensure the record is flushed to disk before returning.
            _currentStream.Flush(flushToDisk: true);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task RunRotationLoopAsync(
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(1));

        try
        {
            while (await timer.WaitForNextTickAsync(
                cancellationToken))
            {
                await _lock.WaitAsync(cancellationToken);

                try
                {
                    if (_completed || _disposed)
                        return;

                    if (_currentStream != null &&
                        DateTime.UtcNow - _segmentOpenedAtUtc >=
                        MaximumSegmentAge)
                    {
                        await CloseCurrentSegmentAsync();
                    }
                }
                finally
                {
                    _lock.Release();
                }
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    private static byte[] Serialize(SpoolRecord record)
    {
        byte[] result = new byte[
            FixedHeaderSize + record.Payload.Length];

        int offset = 0;

        Magic.CopyTo(result, offset);
        offset += 4;

        BinaryPrimitives.WriteUInt16LittleEndian(
            result.AsSpan(offset, 2),
            FormatVersion);
        offset += 2;

        record.EventId.TryWriteBytes(
            result.AsSpan(offset, 16));
        offset += 16;

        record.ConnectionId.TryWriteBytes(
            result.AsSpan(offset, 16));
        offset += 16;

        BinaryPrimitives.WriteUInt64LittleEndian(
            result.AsSpan(offset, 8),
            record.SequenceNumber);
        offset += 8;

        BinaryPrimitives.WriteInt64LittleEndian(
            result.AsSpan(offset, 8),
            record.ReceivedAtUtc.Ticks);
        offset += 8;

        BinaryPrimitives.WriteInt32LittleEndian(
            result.AsSpan(offset, 4),
            record.Payload.Length);
        offset += 4;

        uint checksum =
            SpoolChecksum.Calculate(record.Payload);

        BinaryPrimitives.WriteUInt32LittleEndian(
            result.AsSpan(offset, 4),
            checksum);
        offset += 4;

        record.Payload.CopyTo(result, offset);

        return result;
    }

    private void OpenNewSegment()
    {
        string fileName =
            $"{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid():N}.open";

        _currentFilePath = Path.Combine(
            _spoolDirectory,
            fileName);

        _currentStream = new FileStream(
            _currentFilePath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.Read,
            bufferSize: 64 * 1024,
            options: FileOptions.Asynchronous);

        _segmentOpenedAtUtc = DateTime.UtcNow;
    }

    private async Task CloseCurrentSegmentAsync()
    {
        if (_currentStream == null ||
            _currentFilePath == null)
        {
            return;
        }

        await _currentStream.FlushAsync();

        _currentStream.Flush(flushToDisk: true);

        await _currentStream.DisposeAsync();

        string completedPath =
            Path.ChangeExtension(
                _currentFilePath,
                ".segment");

        File.Move(
            _currentFilePath,
            completedPath);

        _currentStream = null;
        _currentFilePath = null;
    }


    public async Task CompleteAsync()
    {
        // Stop the rotation loop first.
        _rotationCts.Cancel();

        try
        {
            await _rotationTask;
        }
        finally
        {
            await _lock.WaitAsync();

            try
            {
                if (!_completed)
                {
                    if (_disposed)
                    {
                        throw new ObjectDisposedException(
                            nameof(SpoolWriter));
                    }

                    // No further appends are permitted.
                    _completed = true;

                    // Finish the active segment.
                    await CloseCurrentSegmentAsync();
                }
            }
            finally
            {
                _lock.Release();
            }
        }
    }


    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        try
        {
            await CompleteAsync();
        }
        finally
        {
            await _lock.WaitAsync();

            try
            {
                _disposed = true;
            }
            finally
            {
                _lock.Release();

                _lock.Dispose();
                _rotationCts.Dispose();
            }
        }
    }
}

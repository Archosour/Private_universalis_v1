using System.Text.Json;

namespace Private_Universalis_v2_Ingestion.Processing
{
    public sealed class SpoolCheckpoint
    {
        public int Version { get; init; } = 1;

        public string SegmentFileName { get; init; } = string.Empty;

        public long SegmentLength { get; init; }

        public long RecordsProcessed { get; init; }

        public Guid LastEventId { get; init; }

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        public static async Task<SpoolCheckpoint?> LoadAsync(
            string checkpointPath,
            CancellationToken cancellationToken = default)
        {
            if (!File.Exists(checkpointPath))
                return null;

            await using var stream = new FileStream(
                checkpointPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                options: FileOptions.Asynchronous |
                         FileOptions.SequentialScan);

            var checkpoint =
                await JsonSerializer.DeserializeAsync<SpoolCheckpoint>(
                    stream, JsonOptions, cancellationToken);

            if (checkpoint == null ||
                checkpoint.Version != 1 ||
                string.IsNullOrWhiteSpace(checkpoint.SegmentFileName) ||
                checkpoint.SegmentLength < 0 ||
                checkpoint.RecordsProcessed < 0)
            {
                throw new InvalidDataException(
                    $"Invalid spool checkpoint: {checkpointPath}");
            }

            if (checkpoint.RecordsProcessed == 0 &&
                checkpoint.LastEventId != Guid.Empty)
            {
                throw new InvalidDataException(
                    $"Invalid checkpoint event ID: {checkpointPath}");
            }

            if (checkpoint.RecordsProcessed > 0 &&
                checkpoint.LastEventId == Guid.Empty)
            {
                throw new InvalidDataException(
                    $"Missing checkpoint event ID: {checkpointPath}");
            }

            return checkpoint;
        }

        public static async Task SaveAsync(
            string checkpointPath,
            SpoolCheckpoint checkpoint,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(checkpoint);

            string temporaryPath = checkpointPath + ".tmp";

            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                options: FileOptions.Asynchronous |
                         FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    checkpoint,
                    JsonOptions,
                    cancellationToken);

                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            File.Move(
                temporaryPath,
                checkpointPath,
                overwrite: true);
        }
    }

}

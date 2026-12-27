using System.Globalization;
using System.Text;

namespace Private_Universalis_v2_Ingestion.Processing
{
    public static class SpoolCheckpoint
    {
        public static async Task<long> LoadAsync(
            string checkpointPath,
            CancellationToken cancellationToken = default)
        {
            if (!File.Exists(checkpointPath))
                return 0;

            string content = await File.ReadAllTextAsync(
                checkpointPath, cancellationToken);

            if (!long.TryParse(
                content,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out long recordCount) ||
                recordCount < 0)
            {
                throw new InvalidDataException(
                    $"Invalid spool checkpoint: {checkpointPath}");
            }

            return recordCount;
        }

        public static async Task SaveAsync(
            string checkpointPath,
            long recordCount,
            CancellationToken cancellationToken = default)
        {
            if (recordCount < 0)
                throw new ArgumentOutOfRangeException(nameof(recordCount));

            string temporaryPath = checkpointPath + ".tmp";

            byte[] content = Encoding.UTF8.GetBytes(
                recordCount.ToString(CultureInfo.InvariantCulture));

            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                options: FileOptions.Asynchronous |
                         FileOptions.WriteThrough))
            {
                await stream.WriteAsync(content, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, checkpointPath, overwrite: true);
        }
    }
}

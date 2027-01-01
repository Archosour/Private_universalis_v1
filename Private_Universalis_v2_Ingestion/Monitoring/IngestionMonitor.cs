
using Microsoft.Extensions.Options;
using Private_Universalis_v2_Ingestion.Configuration;

namespace Private_Universalis_v2_Ingestion.Monitoring;

public sealed class IngestionMonitor : BackgroundService
{
    private static readonly TimeSpan ReportInterval =
        TimeSpan.FromSeconds(10);

    private readonly IngestionMetrics _metrics;
    private readonly IngestionOptions _options;
    private readonly ILogger<IngestionMonitor> _logger;

    public IngestionMonitor(
        IngestionMetrics metrics,
        IOptions<IngestionOptions> options,
        ILogger<IngestionMonitor> logger)
    {
        _metrics = metrics;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Ingestion monitoring started. Reporting every {Seconds} seconds.",
            ReportInterval.TotalSeconds);

        using var timer = new PeriodicTimer(ReportInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                ReportStatus();
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }

        _logger.LogInformation("Ingestion monitoring stopped.");
    }

    private void ReportStatus()
    {
        IngestionMetricsSnapshot snapshot = _metrics.GetSnapshot();

        DateTime reportTime = DateTime.Now;
        DateTime utcNow = DateTime.UtcNow;

        string lastMessage = snapshot.LastMessageUtc.HasValue
            ? $"{utcNow - snapshot.LastMessageUtc.Value:g} ago"
            : "No messages received yet";

        string lastProcessed = snapshot.LastProcessedUtc.HasValue
            ? $"{utcNow - snapshot.LastProcessedUtc.Value:g} ago"
            : "No messages processed yet";

        string lastClickHouseWrite = snapshot.LastClickHouseWriteUtc.HasValue
            ? $"{snapshot.LastClickHouseWriteUtc.Value:yyyy-MM-dd HH:mm:ss} UTC"
            : "No successful ClickHouse writes yet";

        string lastClickHouseWriteAge = snapshot.LastClickHouseWriteUtc.HasValue
            ? $"{utcNow - snapshot.LastClickHouseWriteUtc.Value:g} ago"
            : "Unknown";

        // Inspect pending spool segments.
        int pendingSegmentCount = 0;
        long pendingSpoolBytes = 0;
        DateTime? oldestPendingSegmentUtc = null;
        string spoolBacklogStatus = "Available";

        try
        {
            if (Directory.Exists(_options.SpoolDirectory))
            {
                foreach (string filePath in Directory.EnumerateFiles(
                    _options.SpoolDirectory,
                    "*.segment",
                    SearchOption.TopDirectoryOnly))
                {
                    var fileInfo = new FileInfo(filePath);

                    pendingSegmentCount++;
                    pendingSpoolBytes += fileInfo.Length;

                    DateTime lastWriteUtc = fileInfo.LastWriteTimeUtc;

                    if (!oldestPendingSegmentUtc.HasValue ||
                        lastWriteUtc < oldestPendingSegmentUtc.Value)
                    {
                        oldestPendingSegmentUtc = lastWriteUtc;
                    }
                }
            }
            else
            {
                spoolBacklogStatus = "Spool directory not found";
            }
        }
        catch (Exception ex)
        {
            spoolBacklogStatus = "Unavailable";

            _logger.LogError(
                ex,
                "Failed to inspect pending spool segments in {SpoolDirectory}.",
                _options.SpoolDirectory);
        }

        string oldestPendingSegment = oldestPendingSegmentUtc.HasValue
            ? $"{utcNow - oldestPendingSegmentUtc.Value:g} ago"
            : "None";

        string oldestPendingSegmentTimestamp =
            oldestPendingSegmentUtc.HasValue
                ? $"{oldestPendingSegmentUtc.Value:yyyy-MM-dd HH:mm:ss} UTC"
                : "None";

        string diskStatus;

        try
        {
            string fullPath = Path.GetFullPath(_options.SpoolDirectory);
            string? root = Path.GetPathRoot(fullPath);

            if (string.IsNullOrWhiteSpace(root))
            {
                diskStatus = "Drive could not be determined";
            }
            else
            {
                var drive = new DriveInfo(root);

                if (!drive.IsReady)
                {
                    diskStatus = "Drive not ready";
                }
                else
                {
                    double freeGB =
                        drive.AvailableFreeSpace / 1024d / 1024d / 1024d;

                    double totalGB =
                        drive.TotalSize / 1024d / 1024d / 1024d;

                    double usedGB = totalGB - freeGB;

                    string status = freeGB <= _options.DiskCriticalThresholdGB
                        ? "CRITICAL"
                        : freeGB <= _options.DiskWarningThresholdGB
                            ? "WARNING"
                            : "Normal";

                    diskStatus =
                        $"{status} | {freeGB:N2} GB free | " +
                        $"{usedGB:N2} GB used | {totalGB:N2} GB total";
                }
            }
        }
        catch (Exception ex)
        {
            diskStatus = "Unavailable";
            _logger.LogError(ex, "Failed to read spool disk status.");
        }

        // Every row is a separate log event so Serilog
        // applies its output template to every line.

        _logger.LogInformation("========== INGESTION STATUS ==========");

        _logger.LogInformation(
            "Report timestamp:       {ReportTimestamp}",
            reportTime.ToString("yyyy-MM-dd HH:mm:ss"));

        _logger.LogInformation(
            "Connection ID:          {ConnectionId}",
            snapshot.ConnectionId?.ToString() ?? "None");

        _logger.LogInformation(
            "Connection state:       {ConnectionState}",
            snapshot.IsConnected ? "Connected" : "Disconnected");

        _logger.LogInformation(
            "Messages persisted:     {MessagesPersisted:N0}",
            snapshot.MessagesPersisted);

        _logger.LogInformation(
            "Total bytes persisted:  {BytesPersisted:N2} MB",
            snapshot.BytesPersisted / 1024d / 1024d);

        _logger.LogInformation(
            "Average message size:   {AverageMessageSize:N2} bytes",
            snapshot.AverageMessageSize);

        _logger.LogInformation(
            "Last message received:  {LastMessage}",
            lastMessage);

        _logger.LogInformation(
            "Raw messages processed: {RawMessagesProcessed:N0}",
            snapshot.RawMessagesProcessed);

        _logger.LogInformation(
            "Listing records:        {ListingRecordsProcessed:N0}",
            snapshot.ListingRecordsProcessed);

        _logger.LogInformation(
            "Sale records:           {SaleRecordsProcessed:N0}",
            snapshot.SaleRecordsProcessed);

        _logger.LogInformation(
            "Last processing:        {LastProcessed}",
            lastProcessed);

        _logger.LogInformation(
            "Last ClickHouse write:  {LastClickHouseWrite}",
            lastClickHouseWrite);

        _logger.LogInformation(
            "ClickHouse write age:   {LastClickHouseWriteAge}",
            lastClickHouseWriteAge);

        _logger.LogInformation(
            "Reconnect attempts:     {ReconnectAttempts:N0}",
            snapshot.ReconnectAttempts);

        _logger.LogInformation("---------- SPOOL BACKLOG ----------");

        _logger.LogInformation(
            "Backlog status:         {BacklogStatus}",
            spoolBacklogStatus);

        _logger.LogInformation(
            "Pending segments:       {PendingSegmentCount:N0}",
            pendingSegmentCount);

        _logger.LogInformation(
            "Pending spool size:     {PendingSpoolSize:N2} MB",
            pendingSpoolBytes / 1024d / 1024d);

        _logger.LogInformation(
            "Oldest pending segment: {OldestPendingSegment}",
            oldestPendingSegment);

        _logger.LogInformation(
            "Oldest segment created: {OldestPendingSegmentTimestamp}",
            oldestPendingSegmentTimestamp);

        _logger.LogInformation("---------- SPOOL DISK SPACE ----------");

        _logger.LogInformation(
            "Disk status:            {DiskStatus}",
            diskStatus);

        _logger.LogInformation(
            "Warning threshold:      {WarningThreshold} GB",
            _options.DiskWarningThresholdGB);

        _logger.LogInformation(
            "Critical threshold:     {CriticalThreshold} GB",
            _options.DiskCriticalThresholdGB);

        _logger.LogInformation("======================================");
    }
}

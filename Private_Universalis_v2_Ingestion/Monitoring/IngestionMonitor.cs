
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

        string lastMessage = snapshot.LastMessageUtc.HasValue
            ? $"{DateTime.UtcNow - snapshot.LastMessageUtc.Value:g} ago"
            : "No messages received yet";

        string lastProcessed = snapshot.LastProcessedUtc.HasValue
            ? $"{DateTime.UtcNow - snapshot.LastProcessedUtc.Value:g} ago"
            : "No messages processed yet";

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

        _logger.LogInformation(
            """
            ========== INGESTION STATUS ==========
            Report timestamp:       {ReportTimestamp}
            Connection ID:          {ConnectionId}
            Connection state:       {ConnectionState}

            Messages persisted:     {MessagesPersisted:N0}
            Total bytes persisted:  {BytesPersisted:N2} MB
            Average message size:   {AverageMessageSize:N2} bytes
            Last message received:  {LastMessage}

            Raw messages processed: {RawMessagesProcessed:N0}
            Listing records:        {ListingRecordsProcessed:N0}
            Sale records:           {SaleRecordsProcessed:N0}
            Last processing:        {LastProcessed}

            Reconnect attempts:     {ReconnectAttempts:N0}

            SPOOL DISK SPACE
            {DiskStatus}
            Warning threshold:      {WarningThreshold} GB
            Critical threshold:     {CriticalThreshold} GB
            ======================================
            """,
            reportTime.ToString("yyyy-MM-dd HH:mm:ss"),
            snapshot.ConnectionId?.ToString() ?? "None",
            snapshot.IsConnected ? "Connected" : "Disconnected",
            snapshot.MessagesPersisted,
            snapshot.BytesPersisted / 1024d / 1024d,
            snapshot.AverageMessageSize,
            lastMessage,
            snapshot.RawMessagesProcessed,
            snapshot.ListingRecordsProcessed,
            snapshot.SaleRecordsProcessed,
            lastProcessed,
            snapshot.ReconnectAttempts,
            diskStatus,
            _options.DiskWarningThresholdGB,
            _options.DiskCriticalThresholdGB);
    }
}

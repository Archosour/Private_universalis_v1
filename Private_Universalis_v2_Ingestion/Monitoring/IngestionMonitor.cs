namespace Private_Universalis_v2_Ingestion.Monitoring;

public sealed class IngestionMonitor : BackgroundService
{
    private static readonly TimeSpan ReportInterval =
        TimeSpan.FromSeconds(10);

    private readonly IngestionMetrics _metrics;
    private readonly ILogger<IngestionMonitor> _logger;

    public IngestionMonitor(
        IngestionMetrics metrics,
        ILogger<IngestionMonitor> logger)
    {
        _metrics = metrics;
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
        Reconnect attempts:     {ReconnectAttempts:N0}
        ======================================
        """,
            reportTime.ToString("yyyy-MM-dd HH:mm:ss"),
            snapshot.ConnectionId?.ToString() ?? "None",
            snapshot.IsConnected ? "Connected" : "Disconnected",
            snapshot.MessagesPersisted,
            snapshot.BytesPersisted / 1024d / 1024d,
            snapshot.AverageMessageSize,
            lastMessage,
            snapshot.ReconnectAttempts);
    }

}


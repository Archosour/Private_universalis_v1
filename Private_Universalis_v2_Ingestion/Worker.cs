
using Private_Universalis_v2_Ingestion.Monitoring;
using Private_Universalis_v2_Ingestion.WebSocket;
using System.Diagnostics;

namespace Private_Universalis_v2_Ingestion;

public sealed class Worker : BackgroundService
{
    private static readonly TimeSpan InitialRetryDelay =
        TimeSpan.FromSeconds(5);

    private static readonly TimeSpan MaximumRetryDelay =
        TimeSpan.FromMinutes(1);

    private static readonly TimeSpan StableConnectionDuration =
        TimeSpan.FromSeconds(60);

    private readonly WebSocketReceiver _receiver;
    private readonly IngestionMetrics _metrics;
    private readonly ILogger<Worker> _logger;

    public Worker(
        WebSocketReceiver receiver,
        IngestionMetrics metrics,
        ILogger<Worker> logger)
    {
        _receiver = receiver;
        _metrics = metrics;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        TimeSpan retryDelay = InitialRetryDelay;
        bool hasAttemptedConnection = false;

        while (!stoppingToken.IsCancellationRequested)
        {
            if (hasAttemptedConnection)
            {
                _metrics.RecordReconnectAttempt();
            }

            hasAttemptedConnection = true;

            long connectionStarted = Stopwatch.GetTimestamp();

            try
            {
                _logger.LogInformation(
                    "Starting Universalis WebSocket connection.");

                await _receiver.RunConnectionAsync(stoppingToken);

                if (stoppingToken.IsCancellationRequested)
                    break;

                _logger.LogWarning(
                    "Universalis connection ended normally.");
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Universalis connection failed.");
            }

            TimeSpan connectionDuration =
                Stopwatch.GetElapsedTime(connectionStarted);

            if (connectionDuration >= StableConnectionDuration)
            {
                retryDelay = InitialRetryDelay;

                _logger.LogInformation(
                    "Connection was stable for {Duration}. Reconnect delay reset.",
                    connectionDuration);
            }

            _logger.LogWarning(
                "Reconnecting to Universalis in {Delay} seconds.",
                retryDelay.TotalSeconds);

            try
            {
                await Task.Delay(retryDelay, stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            double nextDelay = Math.Min(
                retryDelay.TotalSeconds * 2,
                MaximumRetryDelay.TotalSeconds);

            retryDelay = TimeSpan.FromSeconds(nextDelay);
        }

        _logger.LogInformation(
            "Universalis ingestion worker is stopping.");
    }
}

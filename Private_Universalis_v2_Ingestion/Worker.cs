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
        long connectionAttempt = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            connectionAttempt++;

            if (connectionAttempt > 1)
            {
                _metrics.RecordReconnectAttempt();
            }

            long connectionStarted = Stopwatch.GetTimestamp();

            _logger.LogInformation(
                "Starting Universalis WebSocket connection attempt {AttemptNumber}.",
                connectionAttempt);

            try
            {
                await _receiver.RunConnectionAsync(stoppingToken);

                if (stoppingToken.IsCancellationRequested)
                {
                    _logger.LogInformation(
                        "Connection attempt {AttemptNumber} ended because application shutdown was requested.",
                        connectionAttempt);

                    break;
                }

                _logger.LogWarning(
                    "Connection attempt {AttemptNumber} ended normally. The connection will be retried.",
                    connectionAttempt);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                _logger.LogInformation(
                    "Connection attempt {AttemptNumber} was cancelled because application shutdown was requested.",
                    connectionAttempt);

                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Connection attempt {AttemptNumber} failed: {ErrorMessage}",
                    connectionAttempt,
                    exception.Message);
            }

            TimeSpan connectionDuration =
                Stopwatch.GetElapsedTime(connectionStarted);

            _logger.LogInformation(
                "Connection attempt {AttemptNumber} lasted {Duration}.",
                connectionAttempt,
                connectionDuration);

            if (connectionDuration >= StableConnectionDuration)
            {
                retryDelay = InitialRetryDelay;

                _logger.LogInformation(
                    "Connection attempt {AttemptNumber} lasted at least {StableDuration}. Reconnect delay reset to {RetryDelay} seconds.",
                    connectionAttempt,
                    StableConnectionDuration,
                    retryDelay.TotalSeconds);
            }

            _logger.LogWarning(
                "Reconnect scheduled after connection attempt {AttemptNumber}. Next attempt in {RetryDelay} seconds.",
                connectionAttempt,
                retryDelay.TotalSeconds);

            try
            {
                await Task.Delay(retryDelay, stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                _logger.LogInformation(
                    "Reconnect delay cancelled because application shutdown was requested.");

                break;
            }

            double nextDelay = Math.Min(
                retryDelay.TotalSeconds * 2,
                MaximumRetryDelay.TotalSeconds);

            retryDelay = TimeSpan.FromSeconds(nextDelay);
        }

        _logger.LogInformation(
            "Universalis ingestion worker stopped after {ConnectionAttempts} connection attempts.",
            connectionAttempt);
    }
}
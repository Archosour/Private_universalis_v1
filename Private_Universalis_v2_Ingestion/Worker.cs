using Private_Universalis_v2_Ingestion.WebSocket;

namespace Private_Universalis_v2_Ingestion
{
    public sealed class Worker : BackgroundService
    {
        private readonly WebSocketReceiver _receiver;
        private readonly ILogger<Worker> _logger;

        public Worker(
            WebSocketReceiver receiver,
            ILogger<Worker> logger)
        {
            _receiver = receiver;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            TimeSpan retryDelay = TimeSpan.FromSeconds(5);
            TimeSpan maximumRetryDelay = TimeSpan.FromMinutes(1);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    _logger.LogInformation(
                        "Starting Universalis WebSocket connection.");

                    await _receiver.RunConnectionAsync(stoppingToken);

                    if (stoppingToken.IsCancellationRequested)
                        break;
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

                retryDelay = TimeSpan.FromSeconds(
                    Math.Min(retryDelay.TotalSeconds * 2,
                        maximumRetryDelay.TotalSeconds));
            }
        }
    }
}

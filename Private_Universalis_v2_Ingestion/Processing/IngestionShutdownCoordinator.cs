
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Private_Universalis_v2_Ingestion.Spooling;

namespace Private_Universalis_v2_Ingestion.Processing
{
    public sealed class IngestionShutdownCoordinator : IHostedService
    {
        private static readonly TimeSpan DrainTimeout =
            TimeSpan.FromMinutes(5);

        private readonly SpoolWriter _spoolWriter;
        private readonly SpoolProcessor _spoolProcessor;
        private readonly ILogger<IngestionShutdownCoordinator> _logger;

        public IngestionShutdownCoordinator(
            SpoolWriter spoolWriter,
            SpoolProcessor spoolProcessor,
            ILogger<IngestionShutdownCoordinator> logger)
        {
            _spoolWriter = spoolWriter;
            _spoolProcessor = spoolProcessor;
            _logger = logger;
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public async Task StopAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation(
                "Ingestion shutdown coordinator started.");

            // 1. Complete the spool writer.
            try
            {
                _logger.LogInformation(
                    "Closing spool writer.");

                await _spoolWriter.CompleteAsync();

                _logger.LogInformation(
                    "Spool writer closed successfully.");
            }
            catch (Exception exception)
            {
                _logger.LogCritical(
                    exception,
                    "Failed to complete spool writer. " +
                    "Pending data may require recovery during the next startup.");
            }

            // 2. Drain all completed spool segments.
            try
            {
                _logger.LogInformation(
                    "Starting spool processor drain. Maximum duration: {Timeout}.",
                    DrainTimeout);

                bool drained = await _spoolProcessor.DrainAsync(
                    DrainTimeout,
                    cancellationToken);

                if (drained)
                {
                    _logger.LogInformation(
                        "Spool processor drained successfully.");
                }
                else
                {
                    _logger.LogWarning(
                        "Spool processor drain timed out. " +
                        "Remaining segments will be retained for the next startup.");
                }
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(
                    "Spool processor drain was cancelled by the host.");
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Spool processor drain failed. " +
                    "Remaining segments will be retained for the next startup.");
            }

            _logger.LogInformation(
                "Ingestion shutdown coordinator finished.");
        }
    }
}

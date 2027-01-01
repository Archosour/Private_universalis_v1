using Microsoft.Extensions.Options;
using Private_Universalis_v2_Ingestion.Configuration;

namespace Private_Universalis_v2_Ingestion.Monitoring
{
    public sealed class DiskSpaceMonitor : BackgroundService
    {
        private readonly IngestionOptions _options;
        private readonly ILogger<DiskSpaceMonitor> _logger;

        private bool _warningActive;
        private bool _criticalActive;

        public DiskSpaceMonitor(
            IOptions<IngestionOptions> options,
            ILogger<DiskSpaceMonitor> logger)
        {
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "Disk space monitoring started. Directory: {SpoolDirectory}. Check interval: {Interval} seconds.",
                _options.SpoolDirectory,
                _options.DiskCheckIntervalSeconds);

            using var timer = new PeriodicTimer(
                TimeSpan.FromSeconds(_options.DiskCheckIntervalSeconds));

            try
            {
                // Check immediately when the service starts.
                CheckDiskSpace();

                while (await timer.WaitForNextTickAsync(stoppingToken))
                {
                    CheckDiskSpace();
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                // Normal shutdown.
            }

            _logger.LogInformation("Disk space monitoring stopped.");
        }

        private void CheckDiskSpace()
        {
            try
            {
                string fullPath = Path.GetFullPath(_options.SpoolDirectory);

                string? root = Path.GetPathRoot(fullPath);

                if (string.IsNullOrWhiteSpace(root))
                {
                    _logger.LogError(
                        "Could not determine the drive containing spool directory {SpoolDirectory}.",
                        _options.SpoolDirectory);

                    return;
                }

                var drive = new DriveInfo(root);

                if (!drive.IsReady)
                {
                    _logger.LogError(
                        "Spool drive {Drive} is not ready.",
                        root);

                    return;
                }

                long freeBytes = drive.AvailableFreeSpace;

                double freeGB = freeBytes / 1024d / 1024d / 1024d;
                double totalGB = drive.TotalSize / 1024d / 1024d / 1024d;

                bool critical = freeGB <= _options.DiskCriticalThresholdGB;
                bool warning = freeGB <= _options.DiskWarningThresholdGB;

                if (critical)
                {
                    if (!_criticalActive)
                    {
                        _logger.LogCritical(
                            "CRITICAL: Spool disk space is down to {FreeGB:N2} GB. Critical threshold: {ThresholdGB} GB.",
                            freeGB,
                            _options.DiskCriticalThresholdGB);
                    }

                    _criticalActive = true;
                    _warningActive = true;
                }
                else if (warning)
                {
                    if (!_warningActive)
                    {
                        _logger.LogWarning(
                            "WARNING: Spool disk space is down to {FreeGB:N2} GB. Warning threshold: {ThresholdGB} GB.",
                            freeGB,
                            _options.DiskWarningThresholdGB);
                    }

                    _warningActive = true;
                    _criticalActive = false;
                }
                else
                {
                    if (_warningActive || _criticalActive)
                    {
                        _logger.LogInformation(
                            "Spool disk space recovered to {FreeGB:N2} GB. Warning threshold: {ThresholdGB} GB.",
                            freeGB,
                            _options.DiskWarningThresholdGB);
                    }

                    _warningActive = false;
                    _criticalActive = false;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to check spool disk space.");
            }
        }
    }

}

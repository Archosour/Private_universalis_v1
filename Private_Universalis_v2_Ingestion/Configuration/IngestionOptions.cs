namespace Private_Universalis_v2_Ingestion.Configuration;

public sealed class IngestionOptions
{
    public const string SectionName = "Ingestion";

    public string SpoolDirectory { get; set; }
        = @"D:\Private Universalis\Spool";

    public int MaxSegmentSizeMB { get; set; } = 256;

    public int DiskWarningThresholdGB { get; set; } = 20;

    public int DiskCriticalThresholdGB { get; set; } = 10;

    public int DiskCheckIntervalSeconds { get; set; } = 30;
}

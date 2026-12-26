using System;
using System.Collections.Generic;
using System.Text;

namespace Private_Universalis_v2_Ingestion.Configuration
{
    public sealed class IngestionOptions
    {
        public const string SectionName = "Ingestion";

        public string SpoolDirectory { get; set; }
            = @"D:\Private Universalis\Spool";

        public int MaxSegmentSizeMB { get; set; } = 256;
    }
}

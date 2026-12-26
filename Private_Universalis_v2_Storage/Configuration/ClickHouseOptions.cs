namespace Private_Universalis_v2_Storage.Configuration
{
    public sealed class ClickHouseOptions
    {
        public const string SectionName = "ClickHouse";

        public string Host { get; set; } = "192.168.1.187";

        public int Port { get; set; } = 8123;

        public string Protocol { get; set; } = "http";

        public string Database { get; set; } = "universalis";

        public string Username { get; set; } = "universalis_ingest";

        public string Password { get; set; } = string.Empty;
    }
}

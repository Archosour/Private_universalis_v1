using System;
using System.Collections.Generic;
using System.Text;

namespace Private_Universalis_v2_Ingestion.Configuration
{
    public sealed class UniversalisOptions
    {
        public const string SectionName = "Universalis";

        public string WebSocketUrl { get; set; }
            = "wss://universalis.app/api/ws";

        public bool SubscribeToAllWorlds { get; set; } = true;

        public List<int> Worlds { get; set; } = [];

        public List<string> Channels { get; set; } =
        [
            "listings/add",
            "listings/remove",
            "sales/add"
        ];
    }
}

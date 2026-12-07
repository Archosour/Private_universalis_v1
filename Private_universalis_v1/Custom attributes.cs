using System;

namespace Private_universalis_v1
{
    [AttributeUsage(AttributeTargets.Property)]
    public class DataGridColumnAttribute : Attribute
    {
        public string Header { get; set; }
        public int Width { get; set; } = -1;
        public bool Visible { get; set; } = true;
    }
}

namespace Private_Universalis_v2_Ingestion.Spooling
{
    public static class SpoolChecksum
    {
        private static readonly uint[] Table = CreateTable();

        public static uint Calculate(ReadOnlySpan<byte> data)
        {
            uint crc = 0xFFFFFFFF;

            foreach (byte value in data)
            {
                byte index = (byte)(crc ^ value);

                crc = (crc >> 8) ^ Table[index];
            }

            return ~crc;
        }

        private static uint[] CreateTable()
        {
            const uint polynomial = 0xEDB88320;

            uint[] table = new uint[256];

            for (uint i = 0; i < table.Length; i++)
            {
                uint value = i;

                for (int bit = 0; bit < 8; bit++)
                {
                    value = (value & 1) != 0
                        ? (value >> 1) ^ polynomial
                        : value >> 1;
                }

                table[i] = value;
            }

            return table;
        }
    }
}

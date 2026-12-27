using MemoryPack;

namespace MegabonkTogether.Common.Models
{
    [MemoryPackable]
    public partial class QuantizedAngles
    {
        public ushort QuantizedX { get; set; }
        public ushort QuantizedY { get; set; }
        public ushort QuantizedZ { get; set; }
    }
}

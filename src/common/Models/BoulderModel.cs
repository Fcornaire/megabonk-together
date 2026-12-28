using MemoryPack;
using System.Numerics;

namespace MegabonkTogether.Common.Models
{
    [MemoryPackable]
    public partial class BoulderModel
    {
        public uint NetplayId { get; set; }
        public Vector3 Position { get; set; }
        public QuantizedAngles Rotation { get; set; }
    }
}

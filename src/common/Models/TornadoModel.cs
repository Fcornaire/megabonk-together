using MemoryPack;
using System.Numerics;

namespace MegabonkTogether.Common.Models
{
    [MemoryPackable]
    public partial class TornadoModel
    {
        public byte Index { get; set; }
        public Vector3 Position { get; set; }
        public Vector2 Velocity { get; set; }
        public float Size { get; set; }
        public float TimeLeft { get; set; }
    }
}

using MemoryPack;

namespace MegabonkTogether.Common.Messages
{
    [MemoryPackable]
    public partial class StatChanged : IGameNetworkMessage
    {
        public uint OwnerId { get; set; }
        public StatModifierModel Modifier { get; set; }
        public bool Permanent { get; set; }
        public float Timeout { get; set; }
    }
}

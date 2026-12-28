using MemoryPack;

namespace MegabonkTogether.Common.Messages
{
    [MemoryPackable]
    public partial class EnemyDebuffed : IGameNetworkMessage
    {
        public uint EnemyId { get; set; }
        public uint OwnerId { get; set; }
        public int Debuff { get; set; }
        public float Duration { get; set; }
        public int Stacks { get; set; }
    }
}

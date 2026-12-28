using MemoryPack;

namespace MegabonkTogether.Common.Messages
{
    [MemoryPackable]
    public partial class KillingHit : IGameNetworkMessage
    {
        public EnemyDamaged Hit { get; set; }
        public bool IsExecute { get; set; }
    }
}

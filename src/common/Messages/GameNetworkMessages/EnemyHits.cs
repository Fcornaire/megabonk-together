using MemoryPack;
using System.Collections.Generic;

namespace MegabonkTogether.Common.Messages
{
    [MemoryPackable]
    public partial class EnemyHits : IGameNetworkMessage
    {
        public List<EnemyDamaged> Damages { get; set; } = new();
        public List<EnemyDebuffed> Debuffs { get; set; } = new();
        public List<LightningStrike> Strikes { get; set; } = new();
    }
}

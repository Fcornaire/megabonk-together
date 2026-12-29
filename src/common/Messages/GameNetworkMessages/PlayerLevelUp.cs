using MemoryPack;

namespace MegabonkTogether.Common.Messages.GameNetworkMessages
{
    [MemoryPackable]
    public partial class PlayerLevelUp : IGameNetworkMessage
    {
        public uint OwnerId { get; set; }
        public int Level { get; set; }
    }
}

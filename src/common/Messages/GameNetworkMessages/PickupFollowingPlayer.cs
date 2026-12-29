using MemoryPack;
using System.Collections.Generic;

namespace MegabonkTogether.Common.Messages
{
    [MemoryPackable]
    public partial class PickupFollowingPlayer : IGameNetworkMessage
    {
        public uint PlayerId { get; set; }
        public List<uint> PickupIds { get; set; } = new();
    }
}

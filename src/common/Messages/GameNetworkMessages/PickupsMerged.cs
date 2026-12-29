using MemoryPack;

namespace MegabonkTogether.Common.Messages.GameNetworkMessages
{
    [MemoryPackable]
    public partial class PickupsMerged : IGameNetworkMessage
    {
        public uint FromId { get; set; }
        public uint IntoId { get; set; }
    }
}

using MemoryPack;

namespace MegabonkTogether.Common.Messages.GameNetworkMessages
{
    [MemoryPackable]
    public partial class LampStateChanged : IGameNetworkMessage
    {
        public uint LampNetplayId { get; set; }
        public bool IsOn { get; set; }
    }
}

using MemoryPack;

namespace MegabonkTogether.Common.Messages.GameNetworkMessages
{
    [MemoryPackable]
    public partial class CloseEncounter : IGameNetworkMessage
    {
        public bool HadWindow { get; set; }
    }
}

using MemoryPack;

namespace MegabonkTogether.Common.Messages.GameNetworkMessages
{
    [MemoryPackable]
    public partial class EncounterReopened : IGameNetworkMessage
    {
        public uint OwnerId { get; set; }
    }
}

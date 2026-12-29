using MemoryPack;

namespace MegabonkTogether.Common.Messages.GameNetworkMessages
{
    [MemoryPackable]
    public partial class ClockUpdate : IGameNetworkMessage
    {
        public int StageIndex { get; set; }
        public bool IsCrypt { get; set; }
        public float StageTimer { get; set; }
        public float RunTimer { get; set; }
        public float DifficultyTimer { get; set; }
        public float FinalSwarmTimer { get; set; }
        public float CryptTimer { get; set; }
    }
}

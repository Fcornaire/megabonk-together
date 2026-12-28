using MegabonkTogether.Common.Models;
using MemoryPack;

namespace MegabonkTogether.Common.Messages
{
    [MemoryPackable]
    public partial class BouldersUpdate : IGameNetworkMessage
    {
        public BoulderModel[] Boulders { get; set; }
    }
}

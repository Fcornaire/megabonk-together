using MegabonkTogether.Common.Models;
using MemoryPack;

namespace MegabonkTogether.Common.Messages
{
    [MemoryPackable]
    public partial class TornadoesUpdate : IGameNetworkMessage
    {
        public TornadoModel[] Tornadoes { get; set; }
    }
}
